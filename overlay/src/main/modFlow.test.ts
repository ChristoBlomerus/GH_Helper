// @vitest-environment node
import { join } from 'node:path'
import { describe, expect, test, vi, type Mock } from 'vitest'
import type { ModStatus, SetupResult } from './modSchemas'
import { createModFlow, type ModDialogs, type ModFlow, type ModFlowSettings } from './modFlow'
import type { ModStatusAnswer, ModTool } from './modTool'

const GAME = 'D:\\Steam\\steamapps\\common\\Gloomhaven'

function status(overrides: Partial<ModStatus> = {}): ModStatus {
  return {
    gameDirectory: GAME,
    gameFound: true,
    gameRunning: false,
    loader: 'BepInEx5',
    loaderVersion: '5.4.23.6',
    conflictReason: null,
    pluginInstalled: true,
    pluginVersion: '0.2.0',
    bepInExAddedByGhCoach: false,
    manifestError: null,
    ...overrides
  }
}
const answer = (overrides: Partial<ModStatus> = {}): ModStatusAnswer => ({
  ok: true,
  status: status(overrides)
})
const MISSING = { pluginInstalled: false, pluginVersion: null }
const OLD = { pluginVersion: '0.1.0' }

function result(outcome: SetupResult['outcome'], message = `${outcome}.`): SetupResult {
  return { outcome, message, status: status() }
}

interface Rig {
  flow: ModFlow
  tool: {
    status: Mock<ModTool['status']>
    install: Mock<ModTool['install']>
    remove: Mock<ModTool['remove']>
  }
  dialogs: { [K in keyof ModDialogs]: Mock<ModDialogs[K]> }
  settings: ModFlowSettings
  update: Mock<(patch: Partial<ModFlowSettings>) => Promise<boolean>>
  restartHost: Mock<() => Promise<void>>
  exportFolderExists: Mock<() => Promise<boolean>>
  changed: Mock<() => void>
  log: Mock<(message: string) => void>
}

/** `statuses` are the answers to successive status checks; the last one repeats. */
function rig(
  statuses: ModStatusAnswer[],
  options: {
    bundledVersion?: string | null
    settings?: Partial<ModFlowSettings>
    exportFolderExists?: boolean
  } = {}
): Rig {
  const queue = [...statuses]
  const tool = {
    status: vi.fn<ModTool['status']>(async () => (queue.length > 1 ? queue.shift()! : queue[0])),
    install: vi.fn<ModTool['install']>(async () => result('Installed', 'Installed GhCoach 0.2.0.')),
    remove: vi.fn<ModTool['remove']>(async () => result('Removed', 'Removed GhCoach.'))
  }
  const dialogs = {
    offerInstall: vi.fn<ModDialogs['offerInstall']>(async () => 'install'),
    offerFolder: vi.fn<ModDialogs['offerFolder']>(async () => 'later'),
    tell: vi.fn<ModDialogs['tell']>(async () => undefined),
    confirmRemove: vi.fn<ModDialogs['confirmRemove']>(async () => true),
    chooseGameFolder: vi.fn<ModDialogs['chooseGameFolder']>(async () => null)
  }
  const settings: ModFlowSettings = {
    gameDir: null,
    journalDir: 'E:\\Journals',
    exportHintShown: true,
    ...options.settings
  }
  const update = vi.fn(async (patch: Partial<ModFlowSettings>) => {
    Object.assign(settings, patch)
    return true
  })
  const restartHost = vi.fn(async () => undefined)
  const exportFolderExists = vi.fn(async () => options.exportFolderExists ?? true)
  const changed = vi.fn()
  const log = vi.fn()
  const flow = createModFlow({
    tool,
    dialogs,
    bundledVersion: options.bundledVersion === undefined ? '0.2.0' : options.bundledVersion,
    settings: () => settings,
    update,
    exportFolderExists,
    restartHost,
    onChange: changed,
    log
  })
  return { flow, tool, dialogs, settings, update, restartHost, exportFolderExists, changed, log }
}

const told = (r: Rig): string => r.dialogs.tell.mock.calls.map((call) => call[0]).join('\n')

describe('checkAtStart', () => {
  test('asks nothing when the plugin is there and current', async () => {
    const r = rig([answer()])

    await r.flow.checkAtStart()

    expect(r.dialogs.offerInstall).not.toHaveBeenCalled()
    expect(r.dialogs.tell).not.toHaveBeenCalled()
    expect(r.tool.install).not.toHaveBeenCalled()
  })

  test('offers to install when the plugin is missing, and installs when told to', async () => {
    const r = rig([answer(MISSING), answer()])

    await r.flow.checkAtStart()

    expect(r.dialogs.offerInstall).toHaveBeenCalledWith({
      kind: 'offer',
      action: 'install',
      gameDir: GAME,
      installedVersion: null,
      bundledVersion: '0.2.0'
    })
    expect(r.tool.install).toHaveBeenCalledTimes(1)
    expect(told(r)).toContain('Installed GhCoach 0.2.0.')
  })

  test('installs into the folder the user was shown, not whatever the host finds by then', async () => {
    const r = rig([answer(MISSING), answer()])

    await r.flow.checkAtStart()

    expect(r.tool.install).toHaveBeenCalledWith({ gameDir: GAME })
  })

  test('offers to update an older plugin', async () => {
    const r = rig([answer(OLD), answer()])

    await r.flow.checkAtStart()

    expect(r.dialogs.offerInstall.mock.calls[0][0]).toMatchObject({
      action: 'update',
      installedVersion: '0.1.0'
    })
    expect(r.tool.install).toHaveBeenCalledTimes(1)
  })

  test('does nothing more when the user says Later', async () => {
    const r = rig([answer(MISSING)])
    r.dialogs.offerInstall.mockResolvedValue('later')

    await r.flow.checkAtStart()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(r.dialogs.tell).not.toHaveBeenCalled()
  })

  test('lets the user choose another folder, then checks that one', async () => {
    const other = 'E:\\Games\\Gloomhaven'
    const r = rig([
      answer(MISSING),
      answer({ gameDirectory: other, ...MISSING }),
      answer({ gameDirectory: other })
    ])
    r.dialogs.offerInstall.mockResolvedValueOnce('other-folder').mockResolvedValueOnce('install')
    r.dialogs.chooseGameFolder.mockResolvedValue(other)

    await r.flow.checkAtStart()

    expect(r.settings.gameDir).toBe(other)
    expect(r.dialogs.offerInstall).toHaveBeenCalledTimes(2)
    expect(r.tool.install).toHaveBeenCalledTimes(1)
  })

  test('says to close the game when it is running, and installs nothing', async () => {
    const r = rig([answer({ ...MISSING, gameRunning: true })])

    await r.flow.checkAtStart()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(r.dialogs.offerInstall).not.toHaveBeenCalled()
    expect(told(r)).toMatch(/running/i)
    expect(told(r)).toContain('Install or update plugin')
  })

  test('says why when another mod loader is in the way, and that the plugin is not installed', async () => {
    const r = rig([
      answer({ ...MISSING, loader: 'Other', conflictReason: 'MelonLoader is installed.' })
    ])

    await r.flow.checkAtStart()

    expect(told(r)).toContain('MelonLoader is installed.')
    expect(told(r)).toContain('the plugin is not installed')
    expect(r.tool.install).not.toHaveBeenCalled()
  })

  test('says the plugin is not updated, not that it is not installed, when an older one is there', async () => {
    const r = rig([answer({ ...OLD, loader: 'Other', conflictReason: 'Another loader.' })])

    await r.flow.checkAtStart()

    expect(told(r)).toContain('the plugin is not updated')
  })

  test('says nothing about another loader when the plugin is current: there is nothing to do', async () => {
    const r = rig([answer({ loader: 'Other', conflictReason: 'MelonLoader is installed.' })])

    await r.flow.checkAtStart()

    expect(r.dialogs.tell).not.toHaveBeenCalled()
  })

  test('asks for the game folder when the game was not found, and checks it once chosen', async () => {
    const r = rig([{ ok: false, outcome: 'GameNotFound', message: 'Not through Steam.' }, answer()])
    r.dialogs.offerFolder.mockResolvedValue('choose-folder')
    r.dialogs.chooseGameFolder.mockResolvedValue(GAME)

    await r.flow.checkAtStart()

    expect(r.dialogs.offerFolder).toHaveBeenCalledWith('Not through Steam.')
    expect(r.settings.gameDir).toBe(GAME)
    expect(r.dialogs.offerInstall).not.toHaveBeenCalled()
  })

  test('leaves the game folder alone when the user says Later', async () => {
    const r = rig([{ ok: false, outcome: 'GameNotFound', message: 'Not through Steam.' }])

    await r.flow.checkAtStart()

    expect(r.dialogs.chooseGameFolder).not.toHaveBeenCalled()
    expect(r.update).not.toHaveBeenCalled()
  })

  test('only logs when the host could not answer', async () => {
    const r = rig([{ ok: false, outcome: 'Failed', message: 'It broke.' }])

    await r.flow.checkAtStart()

    expect(r.dialogs.tell).not.toHaveBeenCalled()
    expect(r.log).toHaveBeenCalledWith(expect.stringContaining('It broke.'))
  })

  test('has nothing to offer when there is no bundled plugin (running from the repository)', async () => {
    const r = rig([answer(MISSING)], { bundledVersion: null })

    await r.flow.checkAtStart()

    expect(r.dialogs.offerInstall).not.toHaveBeenCalled()
  })

  test('tells the user when the install was refused, and does not pretend it worked', async () => {
    const r = rig([answer(MISSING), answer(MISSING)])
    r.tool.install.mockResolvedValue(result('Conflict', 'Another mod loader is there.'))

    await r.flow.checkAtStart()

    expect(told(r)).toContain('Another mod loader is there.')
    expect(r.update).not.toHaveBeenCalled()
  })
})

describe('the default journal folder', () => {
  const fresh = { settings: { journalDir: null } }

  test('is BepInEx\\GhCoach in the game folder when none was chosen, and the host is restarted to follow it', async () => {
    const r = rig([answer()], fresh)

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe(join(GAME, 'BepInEx', 'GhCoach'))
    expect(r.restartHost).toHaveBeenCalledTimes(1)
  })

  test('is never put over a folder the user chose', async () => {
    const r = rig([answer()])

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe('E:\\Journals')
    expect(r.restartHost).not.toHaveBeenCalled()
  })

  test('is set after an install too', async () => {
    const r = rig([answer(MISSING), answer()], fresh)

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe(join(GAME, 'BepInEx', 'GhCoach'))
  })

  test('waits until the plugin is installed', async () => {
    const r = rig([answer(MISSING)], { ...fresh, bundledVersion: null })

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBeNull()
  })

  test('does not restart the host when the setting could not be saved', async () => {
    const r = rig([answer()], fresh)
    r.update.mockResolvedValue(false)

    await r.flow.checkAtStart()

    expect(r.restartHost).not.toHaveBeenCalled()
  })
})

describe('the plugin’s own folder', () => {
  test('is not known before the host has been asked', () => {
    expect(rig([answer()]).flow.pluginFolder).toBeNull()
  })

  test('is BepInEx\\GhCoach in the game folder once a status shows the game and the plugin', async () => {
    const r = rig([answer()])

    await r.flow.refresh()

    expect(r.flow.pluginFolder).toBe(join(GAME, 'BepInEx', 'GhCoach'))
  })

  test('is not known while the plugin is not installed', async () => {
    const r = rig([answer(MISSING)])

    await r.flow.refresh()

    expect(r.flow.pluginFolder).toBeNull()
  })

  test('is not known when the game was not found', async () => {
    const r = rig([answer({ gameFound: false, pluginInstalled: false, pluginVersion: null })])

    await r.flow.refresh()

    expect(r.flow.pluginFolder).toBeNull()
  })

  test('is not known when the host could not answer', async () => {
    const r = rig([{ ok: false, outcome: 'Failed', message: 'the host did not answer' }])

    await r.flow.refresh()

    expect(r.flow.pluginFolder).toBeNull()
  })
})

describe('the Export YML hint', () => {
  test('is shown once when the game’s export folder is missing, and remembered', async () => {
    const r = rig([answer()], { settings: { exportHintShown: false }, exportFolderExists: false })

    await r.flow.checkAtStart()

    expect(told(r)).toContain('Export YML')
    expect(r.settings.exportHintShown).toBe(true)
  })

  test('is not shown when the export is there', async () => {
    const r = rig([answer()], { settings: { exportHintShown: false }, exportFolderExists: true })

    await r.flow.checkAtStart()

    expect(r.dialogs.tell).not.toHaveBeenCalled()
  })

  test('is not shown again once it has been', async () => {
    const r = rig([answer()], { settings: { exportHintShown: true }, exportFolderExists: false })

    await r.flow.checkAtStart()

    expect(r.dialogs.tell).not.toHaveBeenCalled()
  })
})

describe('installOrUpdate (from the tray)', () => {
  test('installs without asking again, because the user just asked', async () => {
    const r = rig([answer(MISSING), answer()])

    await r.flow.installOrUpdate()

    expect(r.dialogs.offerInstall).not.toHaveBeenCalled()
    expect(r.tool.install).toHaveBeenCalledTimes(1)
    expect(told(r)).toContain('Installed GhCoach 0.2.0.')
  })

  test('says the plugin is up to date when it is', async () => {
    const r = rig([answer()])

    await r.flow.installOrUpdate()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(told(r)).toMatch(/up to date/i)
    expect(told(r)).toContain('0.2.0')
  })

  test('says there is nothing to install when this copy has no bundled plugin', async () => {
    const r = rig([answer(MISSING)], { bundledVersion: null })

    await r.flow.installOrUpdate()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(told(r)).toMatch(/no plugin to install/i)
  })

  test('says to close the game when it is running', async () => {
    const r = rig([answer({ ...OLD, gameRunning: true })])

    await r.flow.installOrUpdate()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(told(r)).toMatch(/running/i)
  })

  test('says why when the host could not answer', async () => {
    const r = rig([{ ok: false, outcome: 'Failed', message: 'It broke.' }])

    await r.flow.installOrUpdate()

    expect(told(r)).toContain('It broke.')
  })

  test('two clicks at once install once: the second is ignored while the first is going on', async () => {
    const r = rig([answer(MISSING), answer(), answer()])

    await Promise.all([r.flow.installOrUpdate(), r.flow.installOrUpdate()])

    expect(r.tool.install).toHaveBeenCalledTimes(1)
    expect(r.dialogs.tell).toHaveBeenCalledTimes(1)
  })

  test('a tray click while a dialog is still waiting for an answer is ignored, not queued behind it', async () => {
    const r = rig([answer(MISSING), answer(MISSING)])
    let answerOffer: (choice: 'install' | 'other-folder' | 'later') => void = () => undefined
    r.dialogs.offerInstall.mockReturnValue(
      new Promise((resolve) => {
        answerOffer = resolve
      })
    )
    const start = r.flow.checkAtStart()
    await vi.waitFor(() => expect(r.dialogs.offerInstall).toHaveBeenCalled())

    await r.flow.installOrUpdate()
    await r.flow.remove()
    await r.flow.chooseGameFolder()

    expect(r.tool.install).not.toHaveBeenCalled()
    expect(r.dialogs.chooseGameFolder).not.toHaveBeenCalled()
    answerOffer('later')
    await start
    // Once it is over, the next click works again.
    r.dialogs.offerInstall.mockResolvedValue('later')
    await r.flow.installOrUpdate()
    expect(r.tool.install).toHaveBeenCalledTimes(1)
  })
})

describe('the journal folder for a plugin that is installed but not offered an update', () => {
  const fresh = { settings: { journalDir: null } }
  const expected = join(GAME, 'BepInEx', 'GhCoach')

  test('is still set when the user says Later to the update, because the old plugin already writes journals', async () => {
    const r = rig([answer(OLD)], fresh)
    r.dialogs.offerInstall.mockResolvedValue('later')

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe(expected)
    expect(r.restartHost).toHaveBeenCalledTimes(1)
  })

  test('is still set when the game is running, so an update has to wait', async () => {
    const r = rig([answer({ ...OLD, gameRunning: true })], fresh)

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe(expected)
  })

  test('is still set when another loader blocks the update', async () => {
    const r = rig([answer({ ...OLD, loader: 'Other', conflictReason: 'Another loader.' })], fresh)

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBe(expected)
  })

  test('is set when the user chooses a folder that already has the plugin, from the tray', async () => {
    const other = 'E:\\Games\\Gloomhaven'
    const r = rig([answer({ gameDirectory: other })], fresh)
    r.dialogs.chooseGameFolder.mockResolvedValue(other)

    await r.flow.chooseGameFolder()

    expect(r.settings.journalDir).toBe(join(other, 'BepInEx', 'GhCoach'))
    expect(r.restartHost).toHaveBeenCalledTimes(1)
  })

  test('is set when the tray says the plugin is up to date', async () => {
    const r = rig([answer()], fresh)

    await r.flow.installOrUpdate()

    expect(r.settings.journalDir).toBe(expected)
  })

  test('is not set when there is no plugin in the game', async () => {
    const r = rig([answer(MISSING)], fresh)
    r.dialogs.offerInstall.mockResolvedValue('later')

    await r.flow.checkAtStart()

    expect(r.settings.journalDir).toBeNull()
  })
})

describe('remove', () => {
  test('asks first, then removes and says what happened', async () => {
    const r = rig([answer(), answer(MISSING)])

    await r.flow.remove()

    expect(r.dialogs.confirmRemove).toHaveBeenCalledWith(GAME)
    expect(r.tool.remove).toHaveBeenCalledTimes(1)
    expect(told(r)).toContain('Removed GhCoach.')
  })

  test('removes nothing when the user says no', async () => {
    const r = rig([answer()])
    r.dialogs.confirmRemove.mockResolvedValue(false)

    await r.flow.remove()

    expect(r.tool.remove).not.toHaveBeenCalled()
    expect(r.dialogs.tell).not.toHaveBeenCalled()
  })

  test('says so when the plugin is not installed, instead of asking', async () => {
    const r = rig([answer(MISSING)])

    await r.flow.remove()

    expect(r.dialogs.confirmRemove).not.toHaveBeenCalled()
    expect(told(r)).toMatch(/isn.t installed/i)
  })

  test('says why when the game cannot be found', async () => {
    const r = rig([{ ok: false, outcome: 'GameNotFound', message: 'Not through Steam.' }])

    await r.flow.remove()

    expect(told(r)).toContain('Not through Steam.')
    expect(r.tool.remove).not.toHaveBeenCalled()
  })

  test('shows the host’s message when it refuses (the game is running)', async () => {
    const r = rig([answer(), answer()])
    r.tool.remove.mockResolvedValue(result('GameRunning', 'Close Gloomhaven first.'))

    await r.flow.remove()

    expect(told(r)).toContain('Close Gloomhaven first.')
  })
})

describe('chooseGameFolder', () => {
  const other = 'E:\\Games\\Gloomhaven'

  test('keeps a folder that holds the game, and refreshes the status', async () => {
    const r = rig([answer({ gameDirectory: other })])
    r.dialogs.chooseGameFolder.mockResolvedValue(other)

    await r.flow.chooseGameFolder()

    expect(r.settings.gameDir).toBe(other)
    expect(r.flow.lines[0]).toBe(`Game: ${other}`)
  })

  test('says so and goes back to the old folder when GH.exe is not in the one chosen', async () => {
    // First the check of the folder chosen, then the check that it is back to the old one.
    const r = rig([answer({ gameFound: false, gameDirectory: other }), answer()], {
      settings: { gameDir: GAME }
    })
    r.dialogs.chooseGameFolder.mockResolvedValue(other)

    await r.flow.chooseGameFolder()

    expect(r.settings.gameDir).toBe(GAME)
    expect(told(r)).toContain(`GH.exe was not found in ${other}.`)
  })

  test('says the folder could not be checked, rather than that it holds no game, when the host failed', async () => {
    const r = rig([{ ok: false, outcome: 'Failed', message: 'It broke.' }, answer()], {
      settings: { gameDir: GAME }
    })
    r.dialogs.chooseGameFolder.mockResolvedValue(other)

    await r.flow.chooseGameFolder()

    expect(told(r)).toContain('could not be checked')
    expect(told(r)).toContain('It broke.')
    expect(told(r)).not.toContain('GH.exe was not found')
    expect(r.settings.gameDir).toBe(GAME)
  })

  test('says so when the old folder could not be saved back either', async () => {
    const r = rig([answer({ gameFound: false, gameDirectory: other }), answer()], {
      settings: { gameDir: GAME }
    })
    r.dialogs.chooseGameFolder.mockResolvedValue(other)
    r.update.mockResolvedValueOnce(true).mockResolvedValueOnce(false)

    await r.flow.chooseGameFolder()

    expect(told(r)).toContain('could not be saved back')
  })

  test('does nothing when the dialog is cancelled', async () => {
    const r = rig([answer()])

    await r.flow.chooseGameFolder()

    expect(r.update).not.toHaveBeenCalled()
    expect(r.tool.status).not.toHaveBeenCalled()
  })

  test('does not check the folder when it could not be saved', async () => {
    const r = rig([answer()])
    r.dialogs.chooseGameFolder.mockResolvedValue(other)
    r.update.mockResolvedValue(false)

    await r.flow.chooseGameFolder()

    expect(r.tool.status).not.toHaveBeenCalled()
  })
})

describe('lines (what the tray shows)', () => {
  test('say it is checking before the first answer, then describe the game', async () => {
    const r = rig([answer()])
    expect(r.flow.lines).toEqual(['Checking the game…'])

    await r.flow.refresh()

    expect(r.flow.lines).toEqual([`Game: ${GAME}`, 'BepInEx 5.4.23.6', 'GhCoach plugin 0.2.0'])
    expect(r.changed).toHaveBeenCalled()
  })
})
