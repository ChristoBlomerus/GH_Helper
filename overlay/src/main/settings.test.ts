// @vitest-environment node
import { mkdtemp, readFile, readdir, rm, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import { nodeFileOps, type FileOps } from './fileOps'
import { DEFAULT_SETTINGS, createSettingsStore, parseSettings } from './settings'

/** An in-memory file system that also records what was done to it, so the order of an atomic write can be checked. */
function memoryFiles(initial: Record<string, string> = {}): FileOps & {
  files: Map<string, string>
  log: string[]
  failNextWrite: boolean
} {
  const files = new Map(Object.entries(initial))
  const log: string[] = []
  const ops = {
    files,
    log,
    failNextWrite: false,
    readText: async (path: string) => files.get(path) ?? null,
    writeText: async (path: string, text: string) => {
      if (ops.failNextWrite) {
        ops.failNextWrite = false
        throw new Error('disk full')
      }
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
    ensureDirectory: async () => {},
    appendText: async () => {},
    size: async () => 0
  }
  return ops
}

const PATH = 'data/settings.json'
const NOW = new Date('2026-11-19T17:50:00Z')

describe('parseSettings', () => {
  it('gives the defaults for an empty object with the right version', () => {
    expect(parseSettings('{"v":1}')).toEqual({ settings: DEFAULT_SETTINGS, corrupt: false })
  })

  it('shares only your own cards until the user chooses otherwise', () => {
    expect(DEFAULT_SETTINGS.cardSharing).toBe('yours')
    expect(parseSettings('{"v":1}').settings.cardSharing).toBe('yours')
  })

  it.each(['yours', 'all', 'none'])('keeps the card sharing choice %s', (mode) => {
    expect(parseSettings(JSON.stringify({ v: 1, cardSharing: mode })).settings.cardSharing).toBe(
      mode
    )
  })

  it('falls back to yours for a card sharing choice that is none of the three, and keeps the rest', () => {
    const { settings, corrupt } = parseSettings('{"v":1,"cardSharing":"everyone","opacity":0.7}')

    expect(corrupt).toBe(false)
    expect(settings.cardSharing).toBe('yours')
    expect(settings.opacity).toBe(0.7)
  })

  it('keeps what is valid and falls back field by field for what is not', () => {
    const { settings, corrupt } = parseSettings(
      JSON.stringify({
        v: 1,
        journalDir: 'D:\\journals',
        opacity: 5,
        ruleset: 'nonsense',
        displayId: 'x'
      })
    )

    expect(corrupt).toBe(false)
    expect(settings.journalDir).toBe('D:\\journals')
    expect(settings.opacity).toBe(DEFAULT_SETTINGS.opacity)
    expect(settings.ruleset).toBe('campaign')
    expect(settings.displayId).toBeNull()
  })

  it('reads hotkeys, falling back for an empty one', () => {
    const { settings } = parseSettings(
      JSON.stringify({ v: 1, hotkeys: { toggle: 'F7', edit: '', ask: 'F8' } })
    )

    expect(settings.hotkeys).toEqual({ toggle: 'F7', edit: 'Shift+F9', ask: 'F8' })
  })

  it('gives the ask key its default in a settings file written before there was one', () => {
    const { settings, corrupt } = parseSettings(
      JSON.stringify({ v: 1, hotkeys: { toggle: 'F7', edit: 'Ctrl+F7' } })
    )

    expect(corrupt).toBe(false)
    expect(settings.hotkeys).toEqual({ toggle: 'F7', edit: 'Ctrl+F7', ask: 'F10' })
  })

  it('falls back to the default ask key when the one saved is empty', () => {
    const { settings } = parseSettings(
      JSON.stringify({ v: 1, hotkeys: { toggle: 'F9', edit: 'Shift+F9', ask: '' } })
    )

    expect(settings.hotkeys.ask).toBe('F10')
  })

  it('drops fields it does not know', () => {
    const { settings } = parseSettings('{"v":1,"surprise":true}')

    expect(settings).not.toHaveProperty('surprise')
  })

  it.each([
    ['not json', 'nope'],
    ['an array', '[]'],
    ['a wrong version', '{"v":2}'],
    ['no version', '{}']
  ])('treats %s as corrupt and gives the defaults', (_name, text) => {
    expect(parseSettings(text)).toEqual({ settings: DEFAULT_SETTINGS, corrupt: true })
  })
})

describe('createSettingsStore', () => {
  it('loads the defaults when there is no file, and writes nothing', async () => {
    const files = memoryFiles()
    const store = createSettingsStore(files, PATH, () => NOW)

    expect(await store.load()).toEqual(DEFAULT_SETTINGS)
    expect(files.log).toEqual([])
  })

  it('loads what was saved', async () => {
    const files = memoryFiles({ [PATH]: '{"v":1,"journalDir":"E:\\\\logs","opacity":0.7}' })
    const store = createSettingsStore(files, PATH, () => NOW)

    const settings = await store.load()

    expect(settings.journalDir).toBe('E:\\logs')
    expect(settings.opacity).toBe(0.7)
    expect(store.current).toBe(settings)
  })

  it('keeps a corrupt file under a dated name and starts from the defaults', async () => {
    const files = memoryFiles({ [PATH]: '{broken' })
    const store = createSettingsStore(files, PATH, () => NOW)

    const settings = await store.load()

    expect(settings).toEqual(DEFAULT_SETTINGS)
    expect(files.files.has(PATH)).toBe(false)
    expect(files.files.get('data/settings.json.corrupt-20261119T175000Z')).toBe('{broken')
  })

  it('writes an update to a temp file and renames it over the real one', async () => {
    const files = memoryFiles()
    const store = createSettingsStore(files, PATH, () => NOW)
    await store.load()

    const updated = await store.update({ journalDir: 'D:\\j' })

    expect(files.log).toEqual([`write ${PATH}.tmp`, `rename ${PATH}.tmp -> ${PATH}`])
    expect(JSON.parse(files.files.get(PATH)!)).toMatchObject({ v: 1, journalDir: 'D:\\j' })
    expect(updated.journalDir).toBe('D:\\j')
    expect(store.current).toBe(updated)
  })

  it('does not change the settings it was loaded with', async () => {
    const store = createSettingsStore(memoryFiles(), PATH, () => NOW)
    const loaded = await store.load()

    await store.update({ opacity: 0.55 })

    expect(loaded.opacity).toBe(DEFAULT_SETTINGS.opacity)
    expect(store.current.opacity).toBe(0.55)
  })

  it('keeps the old settings when the write fails', async () => {
    const files = memoryFiles()
    const store = createSettingsStore(files, PATH, () => NOW)
    const loaded = await store.load()
    files.failNextWrite = true

    await expect(store.update({ opacity: 0.55 })).rejects.toThrow('disk full')

    expect(store.current).toBe(loaded)
  })

  it('refuses a change that makes the settings invalid instead of saving it', async () => {
    const store = createSettingsStore(memoryFiles(), PATH, () => NOW)
    await store.load()

    await expect(store.update({ opacity: 9 })).rejects.toThrow(/opacity/)
  })

  it('applies updates started together one after the other, so none is lost and the temp file is never shared', async () => {
    const files = memoryFiles()
    const store = createSettingsStore(files, PATH, () => NOW)
    await store.load()

    await Promise.all([store.update({ opacity: 0.5 }), store.update({ displayId: 3 })])

    expect(store.current).toMatchObject({ opacity: 0.5, displayId: 3 })
    expect(JSON.parse(files.files.get(PATH)!)).toMatchObject({ opacity: 0.5, displayId: 3 })
    expect(files.log).toEqual([
      `write ${PATH}.tmp`,
      `rename ${PATH}.tmp -> ${PATH}`,
      `write ${PATH}.tmp`,
      `rename ${PATH}.tmp -> ${PATH}`
    ])
  })

  it('carries on with later updates after one failed', async () => {
    const files = memoryFiles()
    const store = createSettingsStore(files, PATH, () => NOW)
    await store.load()
    files.failNextWrite = true

    const failed = store.update({ opacity: 0.5 })
    const next = store.update({ displayId: 7 })

    await expect(failed).rejects.toThrow('disk full')
    await expect(next).resolves.toMatchObject({ displayId: 7, opacity: 1 })
  })
})

describe('folder settings', () => {
  it('accepts drive paths and network shares', async () => {
    const store = createSettingsStore(memoryFiles(), PATH, () => NOW)
    await store.load()

    await store.update({ journalDir: '\\\\REALITYWARP-GAM\\GhCoach', rulesDir: 'D:\\export' })

    expect(store.current).toMatchObject({
      journalDir: '\\\\REALITYWARP-GAM\\GhCoach',
      rulesDir: 'D:\\export'
    })
  })

  it.each(['--rules', '-x', 'journals', '..\\journals', '.\\j'])(
    'refuses %s as a folder: it must be an absolute path that is not an option',
    async (value) => {
      const store = createSettingsStore(memoryFiles(), PATH, () => NOW)
      await store.load()

      await expect(store.update({ journalDir: value })).rejects.toThrow(/journalDir/)
      await expect(store.update({ rulesDir: value })).rejects.toThrow(/rulesDir/)
      await expect(store.update({ gameDir: value })).rejects.toThrow(/gameDir/)
    }
  )

  it('ignores such a folder in a file that was edited by hand, keeping the rest', () => {
    const { settings } = parseSettings(
      '{"v":1,"journalDir":"--rules","rulesDir":"relative","gameDir":"--force","opacity":0.6}'
    )

    expect(settings).toMatchObject({
      journalDir: null,
      rulesDir: null,
      gameDir: null,
      opacity: 0.6
    })
  })
})

describe('game plugin settings', () => {
  it('only take a game folder on a local drive: a network or device path would be reached by merely opening the folder picker', async () => {
    const store = createSettingsStore(memoryFiles(), PATH, () => NOW)
    await store.load()

    await store.update({ gameDir: 'D:\\Steam\\steamapps\\common\\Gloomhaven' })
    for (const value of ['\\\\attacker\\share', '\\\\?\\C:\\x', '\\\\.\\pipe\\x']) {
      await expect(store.update({ gameDir: value })).rejects.toThrow(/gameDir/)
    }
    expect(
      parseSettings('{"v":1,"gameDir":"\\\\\\\\attacker\\\\share"}').settings.gameDir
    ).toBeNull()
  })

  it('start with no game folder chosen and the Export YML hint not yet shown', () => {
    expect(DEFAULT_SETTINGS).toMatchObject({ gameDir: null, exportHintShown: false })
  })

  it('keep a chosen game folder and the shown hint, and fall back when they are wrong', () => {
    expect(
      parseSettings('{"v":1,"gameDir":"E:\\\\Games\\\\Gloomhaven","exportHintShown":true}').settings
    ).toMatchObject({ gameDir: 'E:\\Games\\Gloomhaven', exportHintShown: true })
    expect(parseSettings('{"v":1,"exportHintShown":"yes"}').settings.exportHintShown).toBe(false)
  })
})

describe('nodeFileOps on a real folder', () => {
  it('saves, reads back and replaces settings atomically, leaving no temp file', async () => {
    const folder = await mkdtemp(join(tmpdir(), 'ghcoach-settings-'))
    try {
      const path = join(folder, 'nested', 'settings.json')
      const store = createSettingsStore(nodeFileOps, path, () => NOW)
      await store.load()

      await store.update({ journalDir: 'D:\\one' })
      await store.update({ journalDir: 'D:\\two' })

      expect(JSON.parse(await readFile(path, 'utf8')).journalDir).toBe('D:\\two')
      expect(await readdir(join(folder, 'nested'))).toEqual(['settings.json'])
      expect((await createSettingsStore(nodeFileOps, path, () => NOW).load()).journalDir).toBe(
        'D:\\two'
      )
    } finally {
      await rm(folder, { recursive: true, force: true })
    }
  })

  it('reports a missing file as null, not an error', async () => {
    const folder = await mkdtemp(join(tmpdir(), 'ghcoach-settings-'))
    try {
      expect(await nodeFileOps.readText(join(folder, 'absent.json'))).toBeNull()
      await writeFile(join(folder, 'present.json'), 'x')
      expect(await nodeFileOps.readText(join(folder, 'present.json'))).toBe('x')
    } finally {
      await rm(folder, { recursive: true, force: true })
    }
  })
})
