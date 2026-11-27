// @vitest-environment node
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { EMPTY_LAYOUT_FILE, TILE_IDS, type LayoutFile } from '../shared/layout'
import type { FileOps } from './fileOps'
import { LAYOUT_SAVE_DELAY_MS, createLayoutStore } from './layoutStore'

const PATH = 'data/layout.json'
const NOW = new Date('2026-11-19T17:50:00Z')

function memoryFiles(initial: Record<string, string> = {}): FileOps & {
  files: Map<string, string>
  log: string[]
  failWrites: boolean
} {
  const files = new Map(Object.entries(initial))
  const log: string[] = []
  const ops = {
    files,
    log,
    failWrites: false,
    readText: async (path: string) => files.get(path) ?? null,
    writeText: async (path: string, text: string) => {
      if (ops.failWrites) throw new Error('disk full')
      log.push(`write ${path}`)
      files.set(path, text)
    },
    rename: async (from: string, to: string) => {
      log.push(`rename ${from} -> ${to}`)
      const text = files.get(from)
      if (text === undefined) throw new Error(`no such file ${from}`)
      files.set(to, text)
      files.delete(from)
    },
    ensureDirectory: async () => {
      // Nothing to create: the files live in a map.
    },
    appendText: async () => undefined,
    size: async () => 0
  }
  return ops
}

function layoutWith(x: number): LayoutFile {
  return {
    v: 1,
    displays: {
      '1920x1080@1': {
        tiles: TILE_IDS.map((id, index) => ({ id, x, y: 16 + 8 * index, w: 320, h: 120 })),
        hidden: []
      }
    }
  }
}

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
})

describe('load', () => {
  it('is empty when there is no file', async () => {
    const store = createLayoutStore(memoryFiles(), PATH, () => NOW)

    expect(await store.load()).toEqual(EMPTY_LAYOUT_FILE)
  })

  it('reads a saved layout', async () => {
    const saved = layoutWith(100)
    const store = createLayoutStore(memoryFiles({ [PATH]: JSON.stringify(saved) }), PATH, () => NOW)

    expect(await store.load()).toEqual(saved)
    expect(store.current).toEqual(saved)
  })

  it('moves a damaged file aside, starts empty and reports it', async () => {
    const files = memoryFiles({ [PATH]: '{broken' })
    const problems: string[] = []
    const store = createLayoutStore(
      files,
      PATH,
      () => NOW,
      (message) => problems.push(message)
    )

    expect(await store.load()).toEqual(EMPTY_LAYOUT_FILE)

    expect(files.files.has(PATH)).toBe(false)
    expect(files.files.get('data/layout.json.corrupt-20261119T175000Z')).toBe('{broken')
    expect(problems.join('\n')).toContain('layout')
  })
})

describe('a layout file that could not be read', () => {
  const REAL = JSON.stringify(layoutWith(100))

  async function failedLoad(
    files: ReturnType<typeof memoryFiles>,
    problems: string[]
  ): Promise<ReturnType<typeof createLayoutStore>> {
    const store = createLayoutStore(
      files,
      PATH,
      () => NOW,
      (message) => problems.push(message)
    )
    await expect(store.load()).rejects.toThrow()
    return store
  }

  it('is never overwritten by the changes made afterwards (a busy file is not an empty one)', async () => {
    const files = memoryFiles({ [PATH]: REAL })
    files.readText = async () => {
      throw new Error('EBUSY')
    }
    const problems: string[] = []
    const store = await failedLoad(files, problems)

    store.set(layoutWith(8))
    await store.flush()
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS * 2)

    expect(files.files.get(PATH)).toBe(REAL)
    expect(files.log).toEqual([])
    expect(problems.join('\n')).toContain('not saved')
  })

  it('is not overwritten either when a damaged file cannot be moved aside', async () => {
    const files = memoryFiles({ [PATH]: '{broken' })
    files.rename = async () => {
      throw new Error('EPERM')
    }
    const store = await failedLoad(files, [])

    store.set(layoutWith(8))
    await store.flush()

    expect(files.files.get(PATH)).toBe('{broken')
  })

  it('saves again after a later load succeeds', async () => {
    const files = memoryFiles({ [PATH]: REAL })
    const readText = files.readText
    files.readText = async () => {
      throw new Error('EBUSY')
    }
    const store = await failedLoad(files, [])
    files.readText = readText

    await store.load()
    store.set(layoutWith(16))
    await store.flush()

    expect(JSON.parse(files.files.get(PATH)!)).toEqual(layoutWith(16))
  })
})

describe('saving', () => {
  it('writes after a short pause, as a temp file renamed over the real one', async () => {
    const files = memoryFiles()
    const store = createLayoutStore(files, PATH, () => NOW)
    await store.load()

    store.set(layoutWith(8))
    expect(files.log).toEqual([])
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS)

    expect(files.log).toEqual([`write ${PATH}.tmp`, `rename ${PATH}.tmp -> ${PATH}`])
    expect(JSON.parse(files.files.get(PATH)!)).toEqual(layoutWith(8))
  })

  it('writes only the last of several changes made during the pause', async () => {
    const files = memoryFiles()
    const store = createLayoutStore(files, PATH, () => NOW)
    await store.load()

    store.set(layoutWith(8))
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS - 100)
    store.set(layoutWith(16))
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS - 100)
    expect(files.log).toEqual([])
    await vi.advanceTimersByTimeAsync(100)

    expect(files.log.filter((entry) => entry.startsWith('rename'))).toHaveLength(1)
    expect(JSON.parse(files.files.get(PATH)!)).toEqual(layoutWith(16))
    expect(store.current).toEqual(layoutWith(16))
  })

  it('flush writes a pending change at once, and does nothing when nothing is pending', async () => {
    const files = memoryFiles()
    const store = createLayoutStore(files, PATH, () => NOW)
    await store.load()
    await store.flush()
    expect(files.log).toEqual([])

    store.set(layoutWith(24))
    await store.flush()

    expect(JSON.parse(files.files.get(PATH)!)).toEqual(layoutWith(24))
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS * 2)
    expect(files.log.filter((entry) => entry.startsWith('rename'))).toHaveLength(1)
  })

  it('reports a failed write and still saves the next change', async () => {
    const files = memoryFiles()
    const problems: string[] = []
    const store = createLayoutStore(
      files,
      PATH,
      () => NOW,
      (message) => problems.push(message)
    )
    await store.load()
    files.failWrites = true

    store.set(layoutWith(8))
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS)
    expect(problems.join('\n')).toContain('disk full')

    files.failWrites = false
    store.set(layoutWith(16))
    await vi.advanceTimersByTimeAsync(LAYOUT_SAVE_DELAY_MS)
    expect(JSON.parse(files.files.get(PATH)!)).toEqual(layoutWith(16))
  })
})

describe('accept (what the page sends)', () => {
  it('takes a valid layout and keeps it', async () => {
    const store = createLayoutStore(memoryFiles(), PATH, () => NOW)
    await store.load()

    expect(store.accept(layoutWith(8))).toBe(true)

    expect(store.current).toEqual(layoutWith(8))
  })

  it.each([
    null,
    'text',
    42,
    { v: 1 },
    { v: 2, displays: {} },
    { v: 1, displays: { d: { tiles: [{ id: 'x' }], hidden: [] } } }
  ])('refuses %j and keeps what it had', async (value) => {
    const store = createLayoutStore(memoryFiles(), PATH, () => NOW)
    await store.load()
    store.accept(layoutWith(8))

    expect(store.accept(value)).toBe(false)

    expect(store.current).toEqual(layoutWith(8))
  })
})
