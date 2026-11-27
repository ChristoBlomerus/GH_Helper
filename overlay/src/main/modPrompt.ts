import type { ModStatus } from './modSchemas'
import type { ModStatusAnswer } from './modTool'

export type ModAction = 'install' | 'update'

/** What to do about the game's plugin, decided from the host's status; the dialogs and actions follow in modFlow.ts. */
export type ModAdvice =
  /** Nothing to ask: the plugin is there and current (or there is no bundled plugin to compare with). */
  | { kind: 'ready' }
  | {
      kind: 'offer'
      action: ModAction
      gameDir: string
      installedVersion: string | null
      bundledVersion: string
    }
  /** Something to install or update, but the game is running and its files can't be changed. */
  | { kind: 'game-running'; action: ModAction }
  | { kind: 'game-not-found'; message: string }
  /**
   * Something to install or update, but another mod loader or an unreadable manifest is in the way: GhCoach never overwrites what it
   * doesn't recognise. (A plugin that is already current is never "blocked": there is nothing to do, so nothing to complain about.)
   */
  | { kind: 'blocked'; action: ModAction; reason: string }
  /** The host could not answer. */
  | { kind: 'unavailable'; message: string }

export type ModOffer = Extract<ModAdvice, { kind: 'offer' }>

const VERSION = /^(\d+)(?:\.(\d+))?(?:\.(\d+))?/

/** Compares the numbers at the start of two versions (`0.2.0`, `0.2.0+abc`, `0.3.0-test`); null when either has none. */
export function compareVersions(a: string, b: string): number | null {
  const left = VERSION.exec(a.trim())
  const right = VERSION.exec(b.trim())
  if (left === null || right === null) return null
  for (let part = 1; part <= 3; part++) {
    const difference = Number(left[part] ?? 0) - Number(right[part] ?? 0)
    if (difference !== 0) return difference
  }
  return 0
}

/** True when the installed plugin is older than the bundled one. A newer one (a test build) is left alone. */
export function isOlder(installed: string | null, bundled: string): boolean {
  if (installed === null) return true
  const order = compareVersions(installed, bundled)
  return order !== null && order < 0
}

const notFoundMessage = (status: ModStatus): string =>
  `GH.exe was not found in ${status.gameDirectory}.`

export function adviseOnMod(answer: ModStatusAnswer, bundledVersion: string | null): ModAdvice {
  if (!answer.ok) {
    return answer.outcome === 'GameNotFound'
      ? { kind: 'game-not-found', message: answer.message }
      : { kind: 'unavailable', message: answer.message }
  }
  const { status } = answer
  if (!status.gameFound) return { kind: 'game-not-found', message: notFoundMessage(status) }
  if (bundledVersion === null) return { kind: 'ready' }

  const action: ModAction | null = !status.pluginInstalled
    ? 'install'
    : isOlder(status.pluginVersion, bundledVersion)
      ? 'update'
      : null
  if (action === null) return { kind: 'ready' }
  if (status.loader === 'Other' || status.conflictReason !== null) {
    return {
      kind: 'blocked',
      action,
      reason: status.conflictReason ?? 'Another mod loader is installed next to the game.'
    }
  }
  if (status.manifestError !== null) {
    return { kind: 'blocked', action, reason: status.manifestError }
  }
  if (status.gameRunning) return { kind: 'game-running', action }
  return {
    kind: 'offer',
    action,
    gameDir: status.gameDirectory,
    installedVersion: status.pluginVersion,
    bundledVersion
  }
}

/** The lines the tray shows under Game plugin. */
export function describeModStatus(answer: ModStatusAnswer | null): string[] {
  if (answer === null) return ['Checking the game…']
  if (!answer.ok) return [answer.message]
  const { status } = answer
  if (!status.gameFound) return [notFoundMessage(status)]

  const loader =
    status.loader === 'BepInEx5'
      ? `BepInEx ${status.loaderVersion ?? '(version unknown)'}`
      : status.loader === 'None'
        ? 'BepInEx not installed'
        : (status.conflictReason ?? 'Another mod loader is installed')
  const plugin = status.pluginInstalled
    ? `GhCoach plugin ${status.pluginVersion ?? '(version unknown)'}`
    : 'GhCoach plugin not installed'
  return [
    `Game: ${status.gameDirectory}`,
    loader,
    plugin,
    ...(status.gameRunning ? ['The game is running'] : [])
  ]
}
