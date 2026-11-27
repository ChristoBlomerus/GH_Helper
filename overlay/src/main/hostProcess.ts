import { spawn } from 'node:child_process'
import { StringDecoder } from 'node:string_decoder'
import type { FileOps } from './fileOps'
import type { HostChild, SpawnHandlers } from './hostSupervisor'

/** A protocol line longer than this is not a protocol line (the biggest real `state` message is a few kilobytes). */
export const MAX_LINE_CHARS = 4 * 1024 * 1024
/** The host log is moved aside to `host.log.1` once it would pass this size, so it never grows without limit. */
export const HOST_LOG_MAX_BYTES = 5 * 1024 * 1024

export interface LineBatch {
  lines: string[]
  /** How many lines were thrown away for being longer than the limit. */
  oversize: number
}

export interface LineBuffer {
  push(chunk: Buffer): LineBatch
  /** The stream has ended: gives the last line if it had no line ending. Calling it again gives nothing. */
  end(): LineBatch
}

/**
 * Turns a stream of bytes into lines: UTF-8 safe across chunk boundaries, accepts `\n` and `\r\n`, skips empty lines, and drops a
 * line that grows past `maxChars` without buffering the rest of it.
 */
export function createLineBuffer(maxChars: number): LineBuffer {
  const decoder = new StringDecoder('utf8')
  let pending = ''
  let discarding = false

  return {
    push(chunk) {
      const lines: string[] = []
      let oversize = 0
      let text = decoder.write(chunk)
      while (text.length > 0) {
        const newline = text.indexOf('\n')
        if (newline === -1) {
          if (!discarding) {
            pending += text
            if (pending.length > maxChars) {
              oversize++
              discarding = true
              pending = ''
            }
          }
          break
        }
        const segment = text.slice(0, newline)
        text = text.slice(newline + 1)
        if (discarding) {
          discarding = false
          continue
        }
        const line = pending + segment
        pending = ''
        if (line.length > maxChars) {
          oversize++
          continue
        }
        const trimmed = line.endsWith('\r') ? line.slice(0, -1) : line
        if (trimmed.length > 0) lines.push(trimmed)
      }
      return { lines, oversize }
    },

    end() {
      const rest = decoder.end()
      const last = discarding ? '' : pending + rest
      pending = ''
      discarding = false
      const trimmed = last.endsWith('\r') ? last.slice(0, -1) : last
      if (trimmed.length === 0) return { lines: [], oversize: 0 }
      return trimmed.length > maxChars
        ? { lines: [], oversize: 1 }
        : { lines: [trimmed], oversize: 0 }
    }
  }
}

export interface CappedLog {
  /** Resolves once the text is written (or the attempt failed; a log must never break the app). */
  append(text: string): Promise<void>
}

/** Appends to a log file, keeping the order of calls, and moves a full file to `<path>.1` (replacing the older one) before it passes the cap. */
export function createCappedLog(
  files: FileOps,
  path: string,
  maxBytes: number,
  onError: (error: unknown) => void = () => {}
): CappedLog {
  let size: number | null = null
  let queue: Promise<void> = Promise.resolve()

  async function write(text: string): Promise<void> {
    try {
      size ??= await files.size(path)
      const bytes = Buffer.byteLength(text)
      if (size > 0 && size + bytes > maxBytes) {
        await files.rename(path, `${path}.1`)
        size = 0
      }
      await files.appendText(path, text)
      size += bytes
    } catch (error) {
      size = null
      onError(error)
    }
  }

  return {
    append(text) {
      queue = queue.then(() => write(text))
      return queue
    }
  }
}

/** Starts the host as a hidden child process and adapts it to what the supervisor needs. Failures arrive through `handlers.onError`. */
export function spawnHost(
  launch: { command: string; args: string[] },
  handlers: SpawnHandlers
): HostChild {
  const child = spawn(launch.command, launch.args, {
    windowsHide: true,
    stdio: ['pipe', 'pipe', 'pipe']
  })

  const lineBuffer = createLineBuffer(MAX_LINE_CHARS)
  const stderrDecoder = new StringDecoder('utf8')

  const deliver = ({ lines, oversize }: LineBatch): void => {
    for (const line of lines) handlers.onLine(line)
    for (let i = 0; i < oversize; i++) handlers.onOversize()
  }

  child.stdout.on('data', (chunk: Buffer) => deliver(lineBuffer.push(chunk)))
  child.stderr.on('data', (chunk: Buffer) => {
    const text = stderrDecoder.write(chunk)
    if (text.length > 0) handlers.onStderr(text)
  })
  // A host that already left makes writes fail with EPIPE; the exit handler deals with that, so this is not an error of its own.
  child.stdin.on('error', () => {})
  child.on('error', (error) => {
    // Without a process id the program never started. Any other error (a failed kill, say) leaves the process running, and
    // treating it as dead would start a second host beside it, so it is only noted in the host log.
    if (child.pid === undefined) handlers.onError(error)
    else handlers.onStderr(`[ghcoach] host process error: ${error.message}\n`)
  })
  child.on('close', (code, signal) => {
    deliver(lineBuffer.end())
    const rest = stderrDecoder.end()
    if (rest.length > 0) handlers.onStderr(rest)
    handlers.onExit(code, signal)
  })

  return {
    pid: child.pid,
    endInput() {
      if (!child.stdin.destroyed) child.stdin.end()
    },
    kill() {
      child.kill()
    },
    writeLine(line) {
      if (child.stdin.destroyed || !child.stdin.writable) return false
      child.stdin.write(`${line}\n`)
      return true
    }
  }
}
