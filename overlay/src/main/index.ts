import { electronApp, is } from '@electron-toolkit/utils'
import {
  app,
  dialog,
  globalShortcut,
  ipcMain,
  Menu,
  screen,
  session,
  shell,
  Tray,
  type Display
} from 'electron'
import { stat } from 'node:fs/promises'
import { homedir } from 'os'
import { join } from 'path'
import icon from '../../resources/icon.png?asset'
import { describeStatus } from '../shared/appStatus'
import { ASK_CHANNEL, COMMAND_CHANNEL, DISPLAY_CHANNEL } from '../shared/channels'
import { toggleEdit, toggleVisibility, type OverlayMode } from '../shared/overlayMode'
import { createAskController } from './askController'
import { toDisplayInfo } from './displayInfo'
import { errorForLog, errorSummary } from './errorText'
import { nodeFileOps } from './fileOps'
import { registerHotkeys } from './hotkeys'
import { resolveHostCommand, resolveHostLaunch } from './hostLaunch'
import { createCappedLog, HOST_LOG_MAX_BYTES, spawnHost } from './hostProcess'
import { createHostRelay } from './hostRelay'
import { createHostSupervisor, type Scheduler } from './hostSupervisor'
import { registerLayoutIpc } from './layoutIpc'
import { createLayoutStore } from './layoutStore'
import { createModDialogs } from './modDialogs'
import { createModFlow } from './modFlow'
import { runProcess } from './modProcess'
import { createModTool } from './modTool'
import { createOverlayWindow, type OverlayWindow } from './overlayWindow'
import { createSettingsStore, type Settings } from './settings'
import { buildTrayMenu, type TrayDisplay, type TrayMenuActions } from './trayMenu'

// Lets the end-to-end tests (and a developer) keep the settings, sessions and logs out of the real data folder.
// It has to be set before the single-instance lock, which lives in that folder.
/** How long the tray waits to rebuild its menu after the status line changed. */
const TRAY_STATUS_REFRESH_MS = 1000

// Unpackaged only: an installed app must not let an environment variable move its data or open a test hook.
const userDataOverride = process.env['GHCOACH_USER_DATA']
if (!app.isPackaged && userDataOverride) app.setPath('userData', userDataOverride)

// A tray app: closing every window must not quit it (the overlay is hidden, never closed).
app.on('window-all-closed', () => {})

if (!app.requestSingleInstanceLock()) {
  app.quit()
} else {
  app
    .whenReady()
    .then(start)
    .catch((error: unknown) => {
      dialog.showErrorBox('GhCoach could not start', `Error: ${errorSummary(error)}`)
      app.exit(1)
    })
}

function toTrayDisplay(display: Display): TrayDisplay {
  return {
    id: display.id,
    width: display.size.width,
    height: display.size.height,
    scaleFactor: display.scaleFactor,
    isPrimary: display.id === screen.getPrimaryDisplay().id
  }
}

/** Where the game writes "Export YML" when the user has not pointed the rules folder somewhere else. */
const DEFAULT_EXPORT_FOLDER = join(
  homedir(),
  'AppData',
  'LocalLow',
  'FlamingFowlStudios',
  'Gloomhaven',
  'ModdingExport'
)

async function directoryExists(path: string): Promise<boolean> {
  try {
    return (await stat(path)).isDirectory()
  } catch {
    return false
  }
}

/** The overlay never asks for the camera, location, notifications and so on, so every permission is refused. */
function denyAllPermissions(): void {
  session.defaultSession.setPermissionRequestHandler((_contents, _permission, callback) =>
    callback(false)
  )
  session.defaultSession.setPermissionCheckHandler(() => false)
}

async function start(): Promise<void> {
  electronApp.setAppUserModelId('com.ghcoach.overlay')
  denyAllPermissions()

  const dataDir = app.getPath('userData')
  const logsDir = join(dataDir, 'logs')
  await nodeFileOps.ensureDirectory(logsDir)
  const hostLog = createCappedLog(
    nodeFileOps,
    join(logsDir, 'host.log'),
    HOST_LOG_MAX_BYTES,
    (error) => console.error('Could not write the host log:', errorForLog(error, homedir()))
  )
  const log = (message: string): void => {
    void hostLog.append(`${new Date().toISOString()} [ghcoach] ${message}\n`)
  }

  const settings = createSettingsStore(
    nodeFileOps,
    join(dataDir, 'settings.json'),
    () => new Date()
  )
  try {
    await settings.load()
  } catch (error) {
    log(`Could not read the settings, using the defaults: ${errorForLog(error, homedir())}`)
  }

  const layoutStore = createLayoutStore(
    nodeFileOps,
    join(dataDir, 'layout.json'),
    () => new Date(),
    log
  )
  try {
    await layoutStore.load()
  } catch (error) {
    log(`Could not read the layouts, using the defaults: ${errorForLog(error, homedir())}`)
  }

  let selectedDisplay =
    screen.getAllDisplays().find((display) => display.id === settings.current.displayId) ??
    screen.getPrimaryDisplay()
  let statusLine = ''
  // Only the end-to-end tests set this, to stand in for a second monitor; see the test hook at the end of start().
  let forcedDisplayKey: string | undefined

  const currentDisplayInfo = (): ReturnType<typeof toDisplayInfo> =>
    toDisplayInfo(
      {
        width: selectedDisplay.bounds.width,
        height: selectedDisplay.bounds.height,
        scaleFactor: selectedDisplay.scaleFactor
      },
      forcedDisplayKey
    )
  const pushDisplay = (): void => overlay.send(DISPLAY_CHANNEL, currentDisplayInfo())

  registerLayoutIpc(ipcMain, {
    owns: (sender) => overlay.owns(sender),
    display: currentDisplayInfo,
    store: layoutStore
  })

  const relay = createHostRelay({
    send: (channel, payload) => overlay.send(channel, payload),
    onStatusChange: (status) => {
      const next = describeStatus(status)
      if (next === statusLine) return
      statusLine = next
      refreshTraySoon()
    },
    onAdvice: (message) => asks.onAdvice(message)
  })

  const scheduler: Scheduler = {
    setTimeout: (callback, ms) => setTimeout(callback, ms),
    clearTimeout: (handle) => clearTimeout(handle as NodeJS.Timeout),
    get now() {
      return Date.now()
    }
  }

  const supervisor = createHostSupervisor({
    resolveLaunch: () =>
      resolveHostLaunch(settings.current, {
        packaged: app.isPackaged,
        resourcesPath: process.resourcesPath,
        appPath: app.getAppPath(),
        dataDir,
        env: process.env
      }),
    spawn: spawnHost,
    scheduler,
    log,
    onMessage: relay.onMessage,
    onStderr: (text) => void hostLog.append(text),
    onRunState: (state) => {
      relay.onRunState(state)
      // A host that is not running will not answer an ask it was working on; the Ask tile must not stay on "working".
      if (state.state !== 'running') asks.hostStopped()
    }
  })

  const overlay: OverlayWindow = createOverlayWindow({
    display: selectedDisplay,
    preloadPath: join(__dirname, '../preload/index.js'),
    url: is.dev ? process.env['ELECTRON_RENDERER_URL'] : undefined,
    file: join(__dirname, '../renderer/index.html'),
    onPageLoaded: () => {
      relay.sendCurrent()
      asks.sendCurrent()
      pushDisplay()
    }
  })
  overlay.setOpacity(settings.current.opacity)

  // "What should I do next?" (docs/phase-3-plan.md, P3-M6). The hotkey is global, so the main process owns the question and the page
  // only shows where it has got to.
  const asks = createAskController({
    sendCommand: (command) => supervisor.sendCommand(command),
    push: (view) => overlay.send(ASK_CHANNEL, view),
    scheduler,
    log
  })

  const tray = new Tray(icon)
  let hotkeyFailures: string[] = []

  function refreshTray(): void {
    tray.setToolTip(
      hotkeyFailures.length > 0
        ? `GhCoach overlay (hotkey not available: ${hotkeyFailures.join(', ')})`
        : 'GhCoach overlay'
    )
    tray.setContextMenu(
      Menu.buildFromTemplate(
        buildTrayMenu(
          {
            mode: overlay.mode,
            displays: screen.getAllDisplays().map(toTrayDisplay),
            selectedDisplayId: selectedDisplay.id,
            hotkeyFailures,
            hotkeys: settings.current.hotkeys,
            opacity: settings.current.opacity,
            statusLine: statusLine || describeStatus(relay.status),
            gamePluginLines: modFlow.lines
          },
          actions
        )
      )
    )
  }

  // The status line changes with almost every status message; rebuilding the menu that often would flicker or close an open one.
  let trayRefreshTimer: NodeJS.Timeout | null = null
  function refreshTraySoon(): void {
    if (trayRefreshTimer !== null) return
    trayRefreshTimer = setTimeout(() => {
      trayRefreshTimer = null
      refreshTray()
    }, TRAY_STATUS_REFRESH_MS)
  }

  const setMode = (mode: OverlayMode): void => {
    overlay.setMode(mode)
    refreshTray()
  }

  /** Saves a setting; a failure is logged and shown, and the saved settings stay as they were. */
  const saveSetting = async (patch: Partial<Omit<Settings, 'v'>>): Promise<boolean> => {
    try {
      await settings.update(patch)
      return true
    } catch (error) {
      log(`Could not save the settings: ${errorForLog(error, homedir())}`)
      dialog.showErrorBox(
        'GhCoach',
        `Could not save the settings (${errorSummary(error)}). Details are in the log (Tray > Open data folder).`
      )
      return false
    }
  }

  const selectDisplay = (displayId: number): void => {
    const display =
      screen.getAllDisplays().find((candidate) => candidate.id === displayId) ??
      screen.getPrimaryDisplay()
    selectedDisplay = display
    overlay.moveTo(display)
    pushDisplay()
    refreshTray()
    if (settings.current.displayId !== display.id) void saveSetting({ displayId: display.id })
  }

  /** For menu clicks: a failure is logged instead of becoming an unhandled rejection. */
  const runInBackground = (what: string, task: () => Promise<void>): void => {
    task().catch((error: unknown) => log(`${what} failed: ${errorForLog(error, homedir())}`))
  }

  // The game's plugin: the offer at start and the Game plugin tray menu (docs/phase-1-plan.md §3.4), run through the host's mod command.
  const modFlow = createModFlow({
    tool: createModTool({
      command: resolveHostCommand({
        packaged: app.isPackaged,
        resourcesPath: process.resourcesPath,
        appPath: app.getAppPath(),
        dataDir,
        env: process.env
      }),
      run: runProcess,
      gameDir: () => settings.current.gameDir
    }),
    dialogs: createModDialogs(dialog),
    // Only an installed app carries a plugin to install; from the repository there is nothing to compare with or copy.
    bundledVersion: app.isPackaged ? app.getVersion() : null,
    settings: () => settings.current,
    update: saveSetting,
    exportFolderExists: () => directoryExists(settings.current.rulesDir ?? DEFAULT_EXPORT_FOLDER),
    restartHost: async () => {
      await supervisor.restart()
      refreshTray()
    },
    onChange: refreshTraySoon,
    log
  })

  const chooseFolder = async (title: string, key: 'journalDir' | 'rulesDir'): Promise<void> => {
    const result = await dialog.showOpenDialog({
      title,
      defaultPath: settings.current[key] ?? undefined,
      properties: ['openDirectory']
    })
    const [folder] = result.filePaths
    if (result.canceled || folder === undefined) return
    if (await saveSetting({ [key]: folder })) {
      await supervisor.restart()
      refreshTray()
    }
  }

  const actions: TrayMenuActions = {
    toggleVisibility: () => setMode(toggleVisibility(overlay.mode)),
    toggleEdit: () => setMode(toggleEdit(overlay.mode)),
    // The answer shows on the page, so asking with the overlay hidden brings it back.
    ask: () => {
      if (overlay.mode === 'hidden') setMode('view')
      asks.ask()
    },
    // Reset is an editing action (it comes with the page's undo), so it opens edit mode first.
    resetLayout: () => {
      setMode('edit')
      overlay.send(COMMAND_CHANNEL, 'reset-layout')
    },
    selectDisplay,
    // The window changes only once the setting is saved, so the tray's ticked step always matches what is on screen.
    setOpacity: (opacity) => {
      void saveSetting({ opacity }).then((saved) => {
        if (saved) overlay.setOpacity(opacity)
        refreshTray()
      })
    },
    chooseJournalFolder: () =>
      runInBackground('Choosing the journal folder', () =>
        chooseFolder('Choose the journal folder', 'journalDir')
      ),
    chooseRulesFolder: () =>
      runInBackground('Choosing the rules export folder', () =>
        chooseFolder('Choose the rules export folder', 'rulesDir')
      ),
    installGamePlugin: () =>
      runInBackground('Installing the game plugin', () => modFlow.installOrUpdate()),
    removeGamePlugin: () => runInBackground('Removing the game plugin', () => modFlow.remove()),
    chooseGameFolder: () =>
      runInBackground('Choosing the game folder', () => modFlow.chooseGameFolder()),
    openDataFolder: () => void shell.openPath(dataDir),
    quit: () => app.quit()
  }

  hotkeyFailures = registerHotkeys(globalShortcut, settings.current.hotkeys, actions).failed

  // Follow resolution changes, and fall back to the primary display if the chosen one is unplugged.
  screen.on('display-metrics-changed', () => selectDisplay(selectedDisplay.id))
  screen.on('display-added', refreshTray)
  screen.on('display-removed', () => selectDisplay(selectedDisplay.id))

  app.on('second-instance', () => setMode('view'))
  app.on('will-quit', () => globalShortcut.unregisterAll())

  // Quitting waits for the host: its input is closed, and it is killed after 2 s, so no GhCoach.Host is left behind.
  let quitting = false
  app.on('before-quit', (event) => {
    if (quitting) return
    quitting = true
    event.preventDefault()
    supervisor
      .stop()
      .catch((error: unknown) => log(`Stopping the host failed: ${errorForLog(error, homedir())}`))
      .then(() => layoutStore.flush()) // a layout change from the last half second is not lost
      .finally(() => app.quit())
  })

  if (!app.isPackaged && process.env['GHCOACH_E2E'] === '1') {
    // Only for the end-to-end tests, which have no hotkey to press, no second monitor, and no other way to find the host
    // process or read the combined status.
    Object.assign(globalThis, {
      __ghcoachE2E: {
        hostPid: () => supervisor.pid,
        status: () => relay.status,
        setMode,
        ask: actions.ask,
        resetLayout: actions.resetLayout,
        gamePluginLines: () => modFlow.lines,
        setDisplayKey: (key: string | null) => {
          forcedDisplayKey = key ?? undefined
          pushDisplay()
        }
      }
    })
  }

  setMode('view')
  supervisor.start()

  // An installed app offers the plugin at start; one run from the repository only reads the status for the tray.
  runInBackground('Checking the game plugin', async () => {
    if (app.isPackaged) await modFlow.checkAtStart()
    else await modFlow.refresh()
  })
}
