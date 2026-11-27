// @vitest-environment node
import { describe, expect, it } from 'vitest'
import type { FileOps } from './fileOps'
import { createCappedLog, createLineBuffer, MAX_LINE_CHARS, spawnHost } from './hostProcess'
import type { SpawnHandlers } from './hostSupervisor'

describe('createLineBuffer', () => {
  it('returns each complete line and keeps the unfinished tail for the next chunk', () => {
    const buffer = createLineBuffer(1000)

    expect(buffer.push(Buffer.from('one\ntwo\nthr')).lines).toEqual(['one', 'two'])
    expect(buffer.push(Buffer.from('ee\n')).lines).toEqual(['three'])
  })

  it('removes the carriage return of a Windows line ending', () => {
    const buffer = createLineBuffer(1000)

    expect(buffer.push(Buffer.from('a\r\nb\r\n')).lines).toEqual(['a', 'b'])
  })

  it('does not split a multi-byte character that arrives in two chunks', () => {
    const bytes = Buffer.from('é\n', 'utf8')
    const buffer = createLineBuffer(1000)

    expect(buffer.push(bytes.subarray(0, 1)).lines).toEqual([])
    expect(buffer.push(bytes.subarray(1)).lines).toEqual(['é'])
  })

  it('gives the last line when the stream ends without a line ending', () => {
    const buffer = createLineBuffer(1000)

    buffer.push(Buffer.from('one\ntw'))
    buffer.push(Buffer.from('o'))

    expect(buffer.end().lines).toEqual(['two'])
    expect(buffer.end().lines).toEqual([])
  })

  it('has nothing at the end when the stream stopped on a line ending, or in a dropped line', () => {
    const complete = createLineBuffer(1000)
    complete.push(Buffer.from('one\n'))
    const dropped = createLineBuffer(5)
    dropped.push(Buffer.from('xxxxxxxxxx'))

    expect(complete.end()).toEqual({ lines: [], oversize: 0 })
    expect(dropped.end().lines).toEqual([])
  })

  it('skips empty lines', () => {
    const buffer = createLineBuffer(1000)

    expect(buffer.push(Buffer.from('\n\nx\n\n')).lines).toEqual(['x'])
  })

  it('drops a line longer than the limit, counts it, and carries on with the next one', () => {
    const buffer = createLineBuffer(10)

    const first = buffer.push(Buffer.from('x'.repeat(25)))
    const second = buffer.push(Buffer.from('xxxx\nok\n'))

    expect(first.lines).toEqual([])
    expect(second.lines).toEqual(['ok'])
    expect(first.oversize + second.oversize).toBe(1)
  })

  it('drops a long line that arrives whole together with the short ones around it', () => {
    const buffer = createLineBuffer(10)

    const result = buffer.push(Buffer.from(`a\n${'y'.repeat(30)}\nb\n`))

    expect(result.lines).toEqual(['a', 'b'])
    expect(result.oversize).toBe(1)
  })
})

class MemoryFiles implements FileOps {
  readonly files = new Map<string, string>()
  readonly renames: string[] = []
  async readText(path: string): Promise<string | null> {
    return this.files.get(path) ?? null
  }
  async writeText(path: string, text: string): Promise<void> {
    this.files.set(path, text)
  }
  async appendText(path: string, text: string): Promise<void> {
    this.files.set(path, (this.files.get(path) ?? '') + text)
  }
  async rename(from: string, to: string): Promise<void> {
    this.renames.push(`${from} -> ${to}`)
    const text = this.files.get(from)
    if (text === undefined) throw new Error('missing')
    this.files.set(to, text)
    this.files.delete(from)
  }
  async ensureDirectory(): Promise<void> {
    // Nothing to create: the files live in a map.
  }
  async size(path: string): Promise<number> {
    return Buffer.byteLength(this.files.get(path) ?? '')
  }
}

describe('createCappedLog', () => {
  it('appends text in order', async () => {
    const files = new MemoryFiles()
    const log = createCappedLog(files, 'host.log', 100)

    await log.append('a\n')
    await log.append('b\n')

    expect(files.files.get('host.log')).toBe('a\nb\n')
  })

  it('moves the full file aside to .1 and starts a new one instead of growing past the cap', async () => {
    const files = new MemoryFiles()
    const log = createCappedLog(files, 'host.log', 10)

    await log.append('12345678\n')
    await log.append('next\n')

    expect(files.files.get('host.log.1')).toBe('12345678\n')
    expect(files.files.get('host.log')).toBe('next\n')
  })

  it('counts what is already in the file when it starts', async () => {
    const files = new MemoryFiles()
    files.files.set('host.log', '123456789')
    const log = createCappedLog(files, 'host.log', 10)

    await log.append('abc\n')

    expect(files.files.get('host.log.1')).toBe('123456789')
    expect(files.files.get('host.log')).toBe('abc\n')
  })

  it('keeps the order when appends are not awaited', async () => {
    const files = new MemoryFiles()
    const log = createCappedLog(files, 'host.log', 1000)

    await Promise.all([log.append('1'), log.append('2'), log.append('3')])

    expect(files.files.get('host.log')).toBe('123')
  })

  it('never throws when the disk fails; the next append still works', async () => {
    const files = new MemoryFiles()
    let fail = true
    const original = files.appendText.bind(files)
    files.appendText = async (path, text) => {
      if (fail) throw new Error('disk full')
      await original(path, text)
    }
    const log = createCappedLog(files, 'host.log', 1000)

    await expect(log.append('lost')).resolves.toBeUndefined()
    fail = false
    await log.append('kept')

    expect(files.files.get('host.log')).toBe('kept')
  })
})

function collect(): {
  handlers: SpawnHandlers
  lines: string[]
  errors: Error[]
  oversize: number[]
  exit: Promise<[number | null, string | null]>
} {
  const lines: string[] = []
  const errors: Error[] = []
  const oversize: number[] = []
  let resolveExit!: (value: [number | null, string | null]) => void
  const exit = new Promise<[number | null, string | null]>((resolve) => (resolveExit = resolve))
  return {
    lines,
    errors,
    oversize,
    exit,
    handlers: {
      onLine: (line) => lines.push(line),
      onOversize: () => oversize.push(1),
      onStderr: () => {},
      onExit: (code, signal) => resolveExit([code, signal]),
      onError: (error) => errors.push(error)
    }
  }
}

describe('spawnHost (a real process)', () => {
  it('delivers stdout lines and reports the exit code', async () => {
    const run = collect()

    spawnHost(
      {
        command: process.execPath,
        args: ['-e', "console.log('one'); console.log('two'); process.exit(3)"]
      },
      run.handlers
    )

    expect(await run.exit).toEqual([3, null])
    expect(run.lines).toEqual(['one', 'two'])
  })

  it('delivers a last line that has no line ending when the process ends', async () => {
    const run = collect()

    spawnHost(
      { command: process.execPath, args: ['-e', "process.stdout.write('a\\nlast')"] },
      run.handlers
    )

    await run.exit
    expect(run.lines).toEqual(['a', 'last'])
  })

  it('reports a line longer than the limit apart from the lines, and carries on', async () => {
    const run = collect()
    const script = `process.stdout.write('x'.repeat(${MAX_LINE_CHARS + 10}) + '\\nafter\\n')`

    spawnHost({ command: process.execPath, args: ['-e', script] }, run.handlers)

    await run.exit
    expect(run.oversize).toHaveLength(1)
    expect(run.lines).toEqual(['after'])
  })

  it('ends when its input is closed, which is how the host is asked to finish', async () => {
    const run = collect()
    const script = "process.stdin.resume(); process.stdin.on('end', () => process.exit(0))"

    const child = spawnHost({ command: process.execPath, args: ['-e', script] }, run.handlers)
    expect(child.pid).toBeGreaterThan(0)
    child.endInput()

    expect(await run.exit).toEqual([0, null])
  })

  it('can be killed', async () => {
    const run = collect()

    const child = spawnHost(
      { command: process.execPath, args: ['-e', 'setInterval(() => {}, 1000)'] },
      run.handlers
    )
    child.kill()

    const [code, signal] = await run.exit
    expect(code === 0 && signal === null).toBe(false)
  })

  it('reports a program that does not exist as an error, not an exception', async () => {
    const run = collect()

    spawnHost({ command: 'C:\\definitely\\not\\here.exe', args: [] }, run.handlers)
    await new Promise((resolve) => setTimeout(resolve, 300))

    expect(run.errors).toHaveLength(1)
  })

  it('reaches the host with writeLine', async () => {
    const run = collect()
    const script =
      "process.stdin.setEncoding('utf8'); process.stdin.once('data', d => { console.log('got ' + d.trim()); process.exit(0) })"

    const child = spawnHost({ command: process.execPath, args: ['-e', script] }, run.handlers)
    child.writeLine('{"v":1}')

    await run.exit
    expect(run.lines).toEqual(['got {"v":1}'])
  })
})
