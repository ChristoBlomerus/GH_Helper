import { join } from 'node:path'
import type { ModStatus, SetupResult } from './modSchemas'
import {
  adviseOnMod,
  describeModStatus,
  type ModAction,
  type ModAdvice,
  type ModOffer
} from './modPrompt'
import type { ModStatusAnswer, ModTool } from './modTool'

/** What the user can be asked and told; the Electron dialogs implement this, the tests use fakes. */
export interface ModDialogs {
  /** The first-start dialog: the game folder, what will be added, and Install / Choose another folder… / Later. */
  offerInstall(offer: ModOffer): Promise<'install' | 'other-folder' | 'later'>
  /** The game was not found: offers to pick its folder. */
  offerFolder(message: string): Promise<'choose-folder' | 'later'>
  tell(message: string): Promise<void>
  confirmRemove(gameDir: string): Promise<boolean>
  /** The folder picker; null when cancelled. */
  chooseGameFolder(current: string | null): Promise<string | null>
}

/** The settings the flow reads and changes. */
export interface ModFlowSettings {
  gameDir: string | null
  journalDir: string | null
  exportHintShown: boolean
}

interface ModFlowDeps {
  tool: ModTool
  dialogs: ModDialogs
  /** The plugin version inside this installation; null when running from the repository, where there is none to install. */
  bundledVersion: string | null
  settings(): ModFlowSettings
  /** Saves settings; false when that failed (the user has been told). */
  update(patch: Partial<ModFlowSettings>): Promise<boolean>
  /** True if the game's YML export (ModdingExport) is there. */
  exportFolderExists(): Promise<boolean>
  /** Starts following the journal folder that has just been set. */
  restartHost(): Promise<void>
  /** The status changed, so the tray should show it. */
  onChange(): void
  log(message: string): void
}

/** Where the plugin writes its journals, and reads `sharing.json`: its own folder inside the game's `BepInEx`. */
export function pluginFolderOf(gameDirectory: string): string {
  return join(gameDirectory, 'BepInEx', 'GhCoach')
}

export interface ModFlow {
  /** What the tray shows under Game plugin. */
  readonly lines: string[]
  /** The plugin's own folder; null until a status has shown the game and the plugin to be there. */
  readonly pluginFolder: string | null
  /** Asks the host about the game folder again. */
  refresh(): Promise<ModStatusAnswer>
  /** At app start: offers to install or update the plugin, and sets up the journal folder. */
  checkAtStart(): Promise<void>
  /** Tray ▸ Game plugin ▸ Install or update plugin. */
  installOrUpdate(): Promise<void>
  /** Tray ▸ Game plugin ▸ Remove plugin… */
  remove(): Promise<void>
  /** Tray ▸ Game plugin ▸ Choose game folder… */
  chooseGameFolder(): Promise<void>
}

const EXPORT_HINT =
  'To show the cards in the Deck tile, GhCoach needs the game’s rules export. In Gloomhaven, open the Modding menu and choose “Export YML” once. This is only shown this one time.'

const done = (action: ModAction): string => (action === 'install' ? 'installed' : 'updated')

const blockedText = (advice: Extract<ModAdvice, { kind: 'blocked' }>): string =>
  `${advice.reason}

GhCoach leaves it as it is, so the plugin is not ${done(advice.action)}.`

/**
 * What the app does about the game's plugin (docs/phase-1-plan.md §3.4): the offer at start, the tray actions, the journal folder that
 * follows the plugin, and the one-time hint about the YML export. Everything it touches is passed in, so it is tested with fakes.
 * Only one flow runs at a time: a click on the tray while another flow (say a dialog still waiting for an answer) is going on is
 * ignored, so double clicks cannot start two installs or pile up dialogs.
 */
export function createModFlow(deps: ModFlowDeps): ModFlow {
  const { tool, dialogs, bundledVersion } = deps
  let last: ModStatusAnswer | null = null
  let busy = false

  async function exclusive(task: () => Promise<void>): Promise<void> {
    if (busy) return
    busy = true
    try {
      await task()
    } finally {
      busy = false
    }
  }

  async function refresh(): Promise<ModStatusAnswer> {
    last = await tool.status()
    deps.onChange()
    return last
  }

  /** The journal folder follows the plugin: once it is installed and none was chosen, use the one the plugin writes to. */
  async function settleJournalFolder(status: ModStatus): Promise<void> {
    if (!status.gameFound || !status.pluginInstalled || deps.settings().journalDir !== null) return
    const folder = pluginFolderOf(status.gameDirectory)
    if (await deps.update({ journalDir: folder })) await deps.restartHost()
  }

  async function settleExportHint(): Promise<void> {
    if (deps.settings().exportHintShown || (await deps.exportFolderExists())) return
    await dialogs.tell(EXPORT_HINT)
    await deps.update({ exportHintShown: true })
  }

  /**
   * What follows a plugin that is in place, whether or not it is current: the old one already writes journals, and the overlay
   * should show them whatever the user decided about updating.
   */
  async function settle(current: ModStatusAnswer): Promise<void> {
    if (!current.ok || !current.status.gameFound || !current.status.pluginInstalled) return
    await settleJournalFolder(current.status)
    await settleExportHint()
  }

  /** Installs into the folder the user was shown, not whatever the host would find by the time it runs. */
  async function install(gameDir: string): Promise<void> {
    const result: SetupResult = await tool.install({ gameDir })
    const current = await refresh()
    await dialogs.tell(result.message)
    const worked = ['Installed', 'Updated', 'AlreadyInstalled'].includes(result.outcome)
    if (worked) await settle(current)
  }

  /** Picks a folder and checks it holds the game; returns the status found there, or null (cancelled, not saved, no game). */
  async function pickFolder(): Promise<ModStatusAnswer | null> {
    const previous = deps.settings().gameDir
    const folder = await dialogs.chooseGameFolder(previous)
    if (folder === null || !(await deps.update({ gameDir: folder }))) return null
    const checked = await refresh()
    if (checked.ok && checked.status.gameFound) return checked
    const problem = checked.ok
      ? `GH.exe was not found in ${checked.status.gameDirectory}.`
      : `The folder could not be checked, so it was not kept. ${checked.message}`
    const restored = await deps.update({ gameDir: previous })
    await refresh()
    await dialogs.tell(
      restored
        ? problem
        : `${problem}

The previous game folder could not be saved back either; choose it again under Game plugin ▸ Choose game folder….`
    )
    return null
  }

  async function offerFolderFor(message: string): Promise<ModStatusAnswer | null> {
    return (await dialogs.offerFolder(message)) === 'choose-folder' ? pickFolder() : null
  }

  /** Acts on an answer at app start. */
  async function atStart(current: ModStatusAnswer): Promise<void> {
    const advice: ModAdvice = adviseOnMod(current, bundledVersion)
    switch (advice.kind) {
      case 'ready':
        return settle(current)
      case 'offer': {
        const choice = await dialogs.offerInstall(advice)
        if (choice === 'install') return install(advice.gameDir)
        if (choice === 'other-folder') {
          const picked = await pickFolder()
          if (picked !== null) return atStart(picked)
        }
        return settle(current) // "Later": an older plugin already in place still gets its journal folder
      }
      case 'game-running':
        await dialogs.tell(
          `Gloomhaven is running, so the GhCoach plugin can’t be ${done(advice.action)} yet. Close the game, then choose Game plugin ▸ Install or update plugin in the tray menu.`
        )
        return settle(current)
      case 'game-not-found': {
        const picked = await offerFolderFor(advice.message)
        if (picked !== null) await atStart(picked)
        return
      }
      case 'blocked':
        await dialogs.tell(blockedText(advice))
        return settle(current)
      case 'unavailable':
        deps.log(`Checking the game plugin failed: ${advice.message}`)
    }
  }

  async function installFromTray(): Promise<void> {
    const current = await refresh()
    const advice = adviseOnMod(current, bundledVersion)
    switch (advice.kind) {
      case 'offer':
        return install(advice.gameDir)
      case 'ready': {
        if (bundledVersion === null) {
          return dialogs.tell(
            'This copy of GhCoach has no plugin to install (it is running from the repository).'
          )
        }
        const version = current.ok
          ? (current.status.pluginVersion ?? bundledVersion)
          : bundledVersion
        await dialogs.tell(`The GhCoach plugin is up to date (${version}).`)
        return settle(current)
      }
      case 'game-running':
        await dialogs.tell(
          `Gloomhaven is running, so the GhCoach plugin can’t be ${done(advice.action)} now. Close the game and try again.`
        )
        return settle(current)
      case 'game-not-found': {
        const picked = await offerFolderFor(advice.message)
        if (picked !== null) await installFromTray()
        return
      }
      case 'blocked':
        await dialogs.tell(blockedText(advice))
        return settle(current)
      case 'unavailable':
        return dialogs.tell(advice.message)
    }
  }

  async function removeFromTray(): Promise<void> {
    const current = await refresh()
    if (!current.ok) return dialogs.tell(current.message)
    const { status } = current
    if (!status.gameFound) return dialogs.tell(`GH.exe was not found in ${status.gameDirectory}.`)
    if (!status.pluginInstalled)
      return dialogs.tell('The GhCoach plugin isn’t installed in this game folder.')
    if (!(await dialogs.confirmRemove(status.gameDirectory))) return
    const result = await tool.remove()
    await refresh()
    await dialogs.tell(result.message)
  }

  return {
    get lines() {
      return describeModStatus(last)
    },
    get pluginFolder() {
      return last?.ok && last.status.gameFound && last.status.pluginInstalled
        ? pluginFolderOf(last.status.gameDirectory)
        : null
    },
    refresh,
    checkAtStart: () => exclusive(async () => atStart(await refresh())),
    installOrUpdate: () => exclusive(installFromTray),
    remove: () => exclusive(removeFromTray),
    chooseGameFolder: () =>
      exclusive(async () => {
        const picked = await pickFolder()
        if (picked !== null) await settle(picked)
      })
  }
}
