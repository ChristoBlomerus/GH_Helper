// @vitest-environment node
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { CARD_SHARING_MODES, type CardSharing } from '../shared/cardSharing'
import {
  SHARING_FILE_NAME,
  createCardSharing,
  readSharingMode,
  sharingFileText,
  writeSharingFile
} from './cardSharing'
import type { FileOps } from './fileOps'

const FOLDER = join('G:', 'Steam', 'Gloomhaven', 'BepInEx', 'GhCoach')
const FILE = join(FOLDER, SHARING_FILE_NAME)

/** An in-memory file system that records what was done to it, so the order of the atomic write can be checked. */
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
    ensureDirectory: async (path: string) => {
      log.push(`folder ${path}`)
    },
    appendText: async () => {},
    size: async () => 0
  }
  return ops
}

interface Setup {
  files: ReturnType<typeof memoryFiles>
  saved: CardSharing[]
  logged: string[]
  changes: number
  controller: ReturnType<typeof createCardSharing>
  setCurrent(mode: CardSharing): void
  failSave: boolean
}

function setup(
  options: { folder?: string | null; current?: CardSharing; files?: Record<string, string> } = {}
): Setup {
  const files = memoryFiles(options.files)
  const state: Setup = {
    files,
    saved: [],
    logged: [],
    changes: 0,
    failSave: false,
    setCurrent(mode) {
      current = mode
    },
    controller: undefined as never
  }
  let current: CardSharing = options.current ?? 'yours'
  state.controller = createCardSharing({
    files,
    folder: () => (options.folder === undefined ? FOLDER : options.folder),
    current: () => current,
    save: async (mode) => {
      if (state.failSave) throw new Error('settings are read-only')
      current = mode
      state.saved.push(mode)
    },
    log: (message) => state.logged.push(message),
    onChange: () => {
      state.changes++
    }
  })
  return state
}

describe('the plugin’s file', () => {
  it.each(CARD_SHARING_MODES)('is one line the plugin reads back as %s', (mode) => {
    expect(sharingFileText(mode)).toBe(`{"cardSharing":"${mode}"}\n`)
    expect(readSharingMode(sharingFileText(mode))).toBe(mode)
  })

  it('is read as the plugin reads it: any case, spaces allowed', () => {
    expect(readSharingMode('{ "other": 1,\n  "cardSharing" : " ALL " }')).toBe('all')
  })

  it.each([
    '',
    'not json',
    '{}',
    '{"cardSharing":"everyone"}',
    '{"cardSharing":1}',
    '{"cardSharing":"1"}'
  ])('says no mode for %j', (text) => {
    expect(readSharingMode(text)).toBeNull()
  })

  it('is written to a temp file and renamed, so it is whole or not there', async () => {
    const files = memoryFiles()

    await writeSharingFile(files, FOLDER, 'all')

    expect(files.log).toEqual([
      `folder ${FOLDER}`,
      `write ${FILE}.tmp`,
      `rename ${FILE}.tmp -> ${FILE}`
    ])
    expect(files.files.get(FILE)).toBe('{"cardSharing":"all"}\n')
    expect(files.files.has(`${FILE}.tmp`)).toBe(false)
  })
})

describe('choosing what is shared', () => {
  it('tells the plugin, saves the choice and says it changed', async () => {
    const s = setup()

    expect(await s.controller.choose('all')).toBe(true)

    expect(s.files.files.get(FILE)).toBe('{"cardSharing":"all"}\n')
    expect(s.saved).toEqual(['all'])
    expect(s.controller.mode).toBe('all')
    expect(s.changes).toBe(1)
  })

  it('can be changed back, and the file follows', async () => {
    const s = setup()
    await s.controller.choose('none')

    await s.controller.choose('yours')

    expect(s.files.files.get(FILE)).toBe('{"cardSharing":"yours"}\n')
    expect(s.controller.mode).toBe('yours')
  })

  it('is not made while the plugin’s folder is not known', async () => {
    const s = setup({ folder: null })

    expect(s.controller.canChoose).toBe(false)
    expect(await s.controller.choose('all')).toBe(false)

    expect(s.files.log).toEqual([])
    expect(s.saved).toEqual([])
    expect(s.changes).toBe(0)
    expect(s.logged).toHaveLength(1)
  })

  it('is possible once the folder is known', () => {
    expect(setup().controller.canChoose).toBe(true)
  })

  it('is not saved when the plugin’s file could not be written', async () => {
    const s = setup({ current: 'none' })
    s.files.failWrites = true

    expect(await s.controller.choose('all')).toBe(false)

    expect(s.saved).toEqual([])
    expect(s.controller.mode).toBe('none')
    expect(s.changes).toBe(0)
    expect(s.logged.join('\n')).toContain('disk full')
  })

  it('puts the old choice back in the plugin’s file when the new one could not be saved', async () => {
    const s = setup({ current: 'none' })
    s.failSave = true

    expect(await s.controller.choose('all')).toBe(false)

    expect(s.files.files.get(FILE)).toBe('{"cardSharing":"none"}\n')
    expect(s.controller.mode).toBe('none')
    expect(s.changes).toBe(0)
    expect(s.logged.join('\n')).toContain('settings are read-only')
  })
})

describe('putting the plugin’s file right', () => {
  it('writes nothing for the default when there is no file: the plugin’s own setting rules', async () => {
    const s = setup()

    await s.controller.sync()

    expect(s.files.log).toEqual([])
  })

  it('writes the file for a choice made before the plugin was installed', async () => {
    const s = setup({ current: 'all' })

    await s.controller.sync()

    expect(s.files.files.get(FILE)).toBe('{"cardSharing":"all"}\n')
  })

  it('puts the default back when a file says something else', async () => {
    const s = setup({ files: { [FILE]: '{"cardSharing":"all"}\n' } })

    await s.controller.sync()

    expect(s.files.files.get(FILE)).toBe('{"cardSharing":"yours"}\n')
  })

  it('leaves a file alone that already says the choice, however it is spelled', async () => {
    const s = setup({ current: 'all', files: { [FILE]: '{ "cardSharing" : "ALL" }' } })

    await s.controller.sync()

    expect(s.files.log).toEqual([])
    expect(s.files.files.get(FILE)).toBe('{ "cardSharing" : "ALL" }')
  })

  it('does nothing while the plugin’s folder is not known', async () => {
    const s = setup({ folder: null, current: 'all' })

    await s.controller.sync()

    expect(s.files.log).toEqual([])
  })

  it('tells the log, and does not throw, when the file could not be written', async () => {
    const s = setup({ current: 'all' })
    s.files.failWrites = true

    await expect(s.controller.sync()).resolves.toBeUndefined()

    expect(s.logged.join('\n')).toContain('disk full')
  })
})
