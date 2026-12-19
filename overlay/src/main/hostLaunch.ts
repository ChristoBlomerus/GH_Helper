import { join } from 'node:path'
import type { Settings } from './settings'

/** Everything about the running app that decides how the host is started. Plain data, so the decision is a pure function. */
export interface LaunchEnvironment {
  /** The app was installed (electron-builder), as opposed to run from the repository with `npm run dev` or a built folder. */
  packaged: boolean
  /** `process.resourcesPath`: where the installer puts `host\` and `game-mod\`. */
  resourcesPath: string
  /** The app's own folder; in the repository that is `overlay\`. */
  appPath: string
  /** The data folder (`userData`). */
  dataDir: string
  env: Readonly<Record<string, string | undefined>>
}

export type HostLaunch =
  | { kind: 'launch'; command: string; args: string[] }
  /** Nothing to follow yet: the user has to choose the journal folder first. */
  | { kind: 'idle'; reason: 'no-journal-folder' }

/** The Debug build in the repository, which `npm run dev` and the end-to-end tests build first. */
const DEV_HOST = ['src', 'GhCoach.Host', 'bin', 'Debug', 'net10.0', 'GhCoach.Host.exe']
const SYNTHETIC_JOURNAL = ['tests', 'fixtures', 'journals', 'synthetic.ndjson']

/** The host program: the installed one, or in the repository the Debug build (or `GHCOACH_HOST_PATH`, unpackaged only). */
export function resolveHostCommand(environment: LaunchEnvironment): string {
  const overridden = environment.packaged ? undefined : environment.env.GHCOACH_HOST_PATH?.trim()
  if (overridden) return overridden
  return environment.packaged
    ? join(environment.resourcesPath, 'host', 'GhCoach.Host.exe')
    : join(environment.appPath, '..', ...DEV_HOST)
}

/**
 * Decides what to run. In order: `GHCOACH_HOST_ARGS` (a developer pointing the host at a real journal or at the share), the journal
 * folder from the settings (live), the synthetic journal when running from the repository (replay), otherwise nothing yet.
 * Settings the arguments don't already carry (`--rules`, `--ruleset`, `--sessions-dir`, and for a live game `--records-dir`) are added.
 */
export function resolveHostLaunch(settings: Settings, environment: LaunchEnvironment): HostLaunch {
  // The developer overrides exist only in an unpackaged app: in an installed one, an environment variable (which can be set
  // permanently for a user) must never be able to choose the program that runs or what it follows.
  const overrides = environment.packaged ? {} : environment.env
  const command = resolveHostCommand(environment)

  const override = splitArgs(overrides.GHCOACH_HOST_ARGS ?? '')
  const mode = override.length > 0 ? override : defaultMode(settings, environment)
  if (mode === null) return { kind: 'idle', reason: 'no-journal-folder' }

  const args = [...mode]
  addIfMissing(args, '--sessions-dir', join(environment.dataDir, 'sessions'))
  // Records are kept for the game being played, never for a replay of a saved journal (docs/phase-4-review-plan.md §4l).
  if (args[0] === 'live') addIfMissing(args, '--records-dir', join(environment.dataDir, 'records'))
  addIfMissing(args, '--ruleset', settings.ruleset)
  if (settings.rulesDir !== null) addIfMissing(args, '--rules', settings.rulesDir)
  return { kind: 'launch', command, args }
}

function defaultMode(settings: Settings, environment: LaunchEnvironment): string[] | null {
  if (settings.journalDir !== null) return ['live', '--journal-dir', settings.journalDir]
  if (!environment.packaged)
    return ['replay', '--journal', join(environment.appPath, '..', ...SYNTHETIC_JOURNAL)]
  return null
}

function addIfMissing(args: string[], option: string, value: string): void {
  if (!args.includes(option)) args.push(option, value)
}

/**
 * Splits a command line the way a person types one: spaces separate, double quotes group, and a backslash is just a character
 * (so `C:\my dir` and `\\server\share` need no escaping).
 */
export function splitArgs(text: string): string[] {
  const args: string[] = []
  let current = ''
  let started = false
  let quoted = false
  for (const char of text) {
    if (char === '"') {
      quoted = !quoted
      started = true
    } else if (!quoted && /\s/.test(char)) {
      if (started) args.push(current)
      current = ''
      started = false
    } else {
      current += char
      started = true
    }
  }
  if (started) args.push(current)
  return args
}
