import {
  modStatusSchema,
  setupResultSchema,
  type ModStatus,
  type SetupOutcome,
  type SetupResult
} from './modSchemas'
import { DRIVE_FOLDER_PATTERN } from './settings'

/** What a finished process left behind. The exit code is not used: the host's JSON says everything, also when it exits non-zero. */
export interface ProcessResult {
  exitCode: number
  stdout: string
}

/** Runs a program to its end, within the time given; rejects when it cannot be started or is killed (a timeout). */
export type RunProcess = (
  command: string,
  args: string[],
  timeoutMs?: number
) => Promise<ProcessResult>

/** The answer to "what is the game folder like": a status, or why there is none (game not found, the host failed). */
export type ModStatusAnswer =
  { ok: true; status: ModStatus } | { ok: false; outcome: SetupOutcome; message: string }

export interface ModTool {
  status(): Promise<ModStatusAnswer>
  /** `gameDir` is the folder to install into when it is already known (the one the user was shown); it wins over the settings. */
  install(options?: { force?: boolean; gameDir?: string }): Promise<SetupResult>
  remove(): Promise<SetupResult>
}

interface ModToolDeps {
  /** `GhCoach.Host.exe`. */
  command: string
  run: RunProcess
  /** The game folder the user chose; null lets the host find it through Steam. */
  gameDir(): string | null
}

const MAX_OUTPUT_QUOTED = 300
/** Reading the status touches a few files; a game folder on a dead drive must not hold the tray menu for long. */
export const STATUS_TIMEOUT_MS = 30_000
/**
 * Installing and removing copy and delete files, and the host deliberately ignores Ctrl+C so that it is never stopped half-way; a
 * kill after a timeout would be the same. So this is long past anything slow (a virus scanner, a slow disk), not a working limit.
 */
export const CHANGE_TIMEOUT_MS = 10 * 60_000

/**
 * The host's `mod` command (docs/phase-1-plan.md §3.4), run and read: always with `--json`, and the answer is the last line the host
 * prints. Nothing here throws; a host that cannot be started or says something unreadable becomes a `Failed` outcome with a message.
 */
export function createModTool({ command, run, gameDir }: ModToolDeps): ModTool {
  function args(verb: string, extra: string[], folderOverride?: string): string[] {
    const folder = folderOverride ?? gameDir()
    // The folder comes from the settings or from the host's own status; it is checked again so that it can never pass for an
    // option of the host, and only a local drive path goes on (the host refuses network and device paths for the game anyway).
    const folderArgs =
      folder !== null && DRIVE_FOLDER_PATTERN.test(folder) ? ['--game-dir', folder] : []
    return ['mod', verb, '--json', ...extra, ...folderArgs]
  }

  async function call(
    verb: string,
    extra: string[] = [],
    options: { folder?: string; changes?: boolean } = {}
  ): Promise<ProcessResult | string> {
    const timeout = options.changes === true ? CHANGE_TIMEOUT_MS : STATUS_TIMEOUT_MS
    try {
      return await run(command, args(verb, extra, options.folder), timeout)
    } catch (error) {
      return notRun(error, options.changes === true)
    }
  }

  async function setupResult(
    verb: string,
    extra: string[] = [],
    folder?: string
  ): Promise<SetupResult> {
    const done = await call(verb, extra, { folder, changes: true })
    if (typeof done === 'string') return failed(done)
    const parsed = setupResultSchema.safeParse(lastJsonLine(done.stdout))
    return parsed.success ? parsed.data : failed(unreadable(done))
  }

  return {
    async status() {
      const done = await call('status')
      if (typeof done === 'string') return { ok: false, outcome: 'Failed', message: done }
      const line = lastJsonLine(done.stdout)
      const status = modStatusSchema.safeParse(line)
      if (status.success) return { ok: true, status: status.data }
      const result = setupResultSchema.safeParse(line)
      if (result.success)
        return { ok: false, outcome: result.data.outcome, message: result.data.message }
      return { ok: false, outcome: 'Failed', message: unreadable(done) }
    },
    install: (options) =>
      setupResult('install', options?.force === true ? ['--force'] : [], options?.gameDir),
    remove: () => setupResult('remove')
  }
}

/** Why the host did not run to its end, without the command line (which holds paths) that Node puts in its error text. */
function notRun(error: unknown, changesFiles: boolean): string {
  if ((error as { killed?: boolean } | null)?.killed === true) {
    return `The GhCoach host took too long, so it was stopped.${changesFiles ? ' The game folder may be only partly changed; run Install or update plugin again.' : ''}`
  }
  const code = (error as { code?: unknown } | null)?.code
  const detail =
    typeof code === 'string'
      ? code
      : error instanceof Error
        ? error.message.slice(0, MAX_OUTPUT_QUOTED)
        : String(error)
  return `The GhCoach host could not be run (${detail}).`
}

function failed(message: string): SetupResult {
  return { outcome: 'Failed', message, status: null }
}

function unreadable(done: ProcessResult): string {
  const said = done.stdout.trim().slice(-MAX_OUTPUT_QUOTED)
  return `The GhCoach host's answer could not be read (exit code ${done.exitCode})${said === '' ? '.' : `: ${said}`}`
}

/** The last non-empty line of the output, parsed; undefined when there is none or it is not JSON. */
function lastJsonLine(stdout: string): unknown {
  const line = stdout
    .split(/\r?\n/)
    .map((candidate) => candidate.trim())
    .filter((candidate) => candidate !== '')
    .pop()
  if (line === undefined) return undefined
  try {
    return JSON.parse(line) as unknown
  } catch {
    return undefined
  }
}
