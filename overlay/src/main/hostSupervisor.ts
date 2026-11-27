import { parseHostLine, type HostMessage } from '../shared/protocol'
import type { HostLaunch } from './hostLaunch'

/** Wait this long after the 1st, 2nd, 3rd... crash in a row before starting the host again; the last value repeats. */
export const RESTART_DELAYS_MS = [1000, 2000, 5000, 10_000, 30_000] as const
/** A host that has run this long without dying is healthy: its next crash starts the delays over at 1 s. */
export const HEALTHY_AFTER_MS = 60_000
/** How long a host gets to leave after its input is closed before it is killed. */
export const STOP_GRACE_MS = 2000
/** After this many invalid lines from one host process, the rest are dropped without being logged. */
const MAX_LOGGED_INVALID = 20

export type HostRunState =
  /** Nothing to follow yet (no journal folder), or not started. */
  | { state: 'idle'; reason: string }
  | { state: 'starting' }
  | { state: 'running'; pid: number | undefined }
  /** The host died; it is started again in `inMs`. `attempt` counts the crashes in a row. */
  | { state: 'restarting'; inMs: number; attempt: number; lastExit: string }
  /** A replay ended by itself with exit code 0, so it isn't restarted. (A live host that exits is a crash.) */
  | { state: 'finished' }
  | { state: 'stopped' }

/** The part of a running host process the supervisor uses. */
export interface HostChild {
  readonly pid: number | undefined
  /** Closes the host's stdin, which is how it is asked to finish. */
  endInput(): void
  kill(): void
  /** Writes one line to the host's stdin; false when it could not be (the input is closed or destroyed). */
  writeLine(line: string): boolean
}

/** What the overlay asks of the host besides stopping it (docs/overlay-protocol.md §3). Closing its input is how it is asked to stop. */
export interface HostCommand {
  type: 'ask'
  id: number
}

export interface SpawnHandlers {
  /** One complete line of stdout, without its line ending. */
  onLine(line: string): void
  /** A line of stdout was longer than the limit and was thrown away. */
  onOversize(): void
  onStderr(text: string): void
  onExit(code: number | null, signal: string | null): void
  /** The process could not be started or broke. */
  onError(error: Error): void
}

export type SpawnHost = (
  launch: { command: string; args: string[] },
  handlers: SpawnHandlers
) => HostChild

export interface Scheduler {
  setTimeout(callback: () => void, ms: number): unknown
  clearTimeout(handle: unknown): void
  /** Milliseconds; only differences are used. */
  readonly now: number
}

export interface SupervisorDeps {
  resolveLaunch(): HostLaunch
  spawn: SpawnHost
  scheduler: Scheduler
  log(message: string): void
  onMessage(message: HostMessage): void
  onStderr(text: string): void
  onRunState(state: HostRunState): void
}

export interface HostSupervisor {
  readonly state: HostRunState
  readonly pid: number | undefined
  /** Starts the host (or waits idle if there is nothing to follow). Does nothing after `stop`. */
  start(): void
  /** Sends the running host a command as one protocol line. False when there is no host to send it to or it could not be written; never throws. */
  sendCommand(command: HostCommand): boolean
  /** The settings changed: closes the current host and starts a new one at once, forgetting earlier failures. Calls made meanwhile share the one restart. */
  restart(): Promise<void>
  /** Closes the host's input, kills it after 2 s, and never starts it again. Safe to call more than once. */
  stop(): Promise<void>
}

interface RunningHost {
  host: HostChild
  generation: number
  startedAt: number
  /** Only a replay is expected to end by itself. */
  isReplay: boolean
  /** We asked it to end, so its exit is not a crash. */
  intentional: boolean
  /** Set once it has been asked to leave, so asking again waits for the same exit. */
  leaving: Promise<void> | null
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}

export function createHostSupervisor(deps: SupervisorDeps): HostSupervisor {
  const { scheduler } = deps
  let state: HostRunState = { state: 'idle', reason: 'not started' }
  let started = false
  let stopped = false
  let generation = 0
  let attempt = 0
  let current: RunningHost | null = null
  let restartTimer: unknown = null
  let killTimer: unknown = null
  let exitWaiters: (() => void)[] = []
  let stopPromise: Promise<void> | null = null
  let restartPromise: Promise<void> | null = null

  /** Runs a listener; one that throws is logged and must never take the supervision down with it. */
  function guarded(what: string, action: () => void): void {
    try {
      action()
    } catch (error) {
      deps.log(`${what} failed: ${messageOf(error)}`)
    }
  }

  const setState = (next: HostRunState): void => {
    state = next
    guarded('Reporting the host state', () => deps.onRunState(next))
  }

  const releaseWaiters = (): void => {
    const waiting = exitWaiters
    exitWaiters = []
    for (const resolve of waiting) resolve()
  }

  function launch(): void {
    if (stopped || current !== null) return
    let decision: HostLaunch
    try {
      decision = deps.resolveLaunch()
    } catch (error) {
      scheduleRestart(null, messageOf(error))
      return
    }
    if (decision.kind === 'idle') {
      setState({ state: 'idle', reason: decision.reason })
      return
    }
    setState({ state: 'starting' })
    const mine = ++generation
    let invalidSeen = 0
    const noteInvalid = (reason: string): void => {
      invalidSeen++
      if (invalidSeen <= MAX_LOGGED_INVALID) {
        deps.log(`Dropped an invalid line from the host: ${reason}`)
      } else if (invalidSeen === MAX_LOGGED_INVALID + 1) {
        deps.log(
          'No more invalid lines from this host will be logged; further invalid lines are dropped.'
        )
      }
    }

    let host: HostChild
    try {
      host = deps.spawn(decision, {
        onLine(line) {
          if (current?.generation !== mine) return
          const parsed = parseHostLine(line)
          if (parsed.kind === 'message') {
            guarded('Handling a host message', () => deps.onMessage(parsed.message))
          } else if (parsed.kind === 'invalid') {
            noteInvalid(parsed.reason)
          }
        },
        onOversize() {
          if (current?.generation === mine) noteInvalid('a line longer than the limit')
        },
        onStderr(text) {
          if (current?.generation === mine) {
            guarded('Handling host output', () => deps.onStderr(text))
          }
        },
        onExit(code, signal) {
          const reason =
            code !== null ? `exit code ${code}` : signal !== null ? `signal ${signal}` : 'exited'
          ended(mine, reason, code === 0)
        },
        onError(error) {
          ended(mine, error.message, false)
        }
      })
    } catch (error) {
      scheduleRestart(null, messageOf(error))
      return
    }
    current = {
      host,
      generation: mine,
      startedAt: scheduler.now,
      isReplay: decision.args[0] === 'replay',
      intentional: false,
      leaving: null
    }
    setState({ state: 'running', pid: host.pid })
  }

  /** The host process with this generation has ended (or failed); ignores events from processes already replaced. */
  function ended(mine: number, reason: string, cleanExit: boolean): void {
    if (current?.generation !== mine) return
    const gone = current
    current = null
    if (killTimer !== null) {
      scheduler.clearTimeout(killTimer)
      killTimer = null
    }
    releaseWaiters()
    if (gone.intentional || stopped) return
    if (cleanExit && gone.isReplay) {
      setState({ state: 'finished' })
      return
    }
    scheduleRestart(gone.startedAt, reason)
  }

  function scheduleRestart(startedAt: number | null, reason: string): void {
    if (startedAt !== null && scheduler.now - startedAt >= HEALTHY_AFTER_MS) attempt = 0
    const delay = RESTART_DELAYS_MS[Math.min(attempt, RESTART_DELAYS_MS.length - 1)]
    attempt++
    setState({ state: 'restarting', inMs: delay, attempt, lastExit: reason })
    restartTimer = scheduler.setTimeout(() => {
      restartTimer = null
      launch()
    }, delay)
  }

  /**
   * Closes the host's input and waits for it to leave; after the grace period it is killed and not waited for any longer.
   * Asking twice shares the first request's wait and timer.
   */
  function terminate(running: RunningHost): Promise<void> {
    running.leaving ??= new Promise<void>((resolve) => {
      exitWaiters.push(resolve)
      running.intentional = true
      running.host.endInput()
      const timer = scheduler.setTimeout(() => {
        if (killTimer === timer) killTimer = null
        running.host.kill()
        if (current === running) current = null
        releaseWaiters()
      }, STOP_GRACE_MS)
      killTimer = timer
    })
    return running.leaving
  }

  function cancelRestart(): void {
    if (restartTimer !== null) {
      scheduler.clearTimeout(restartTimer)
      restartTimer = null
    }
  }

  return {
    get state() {
      return state
    },
    get pid() {
      return current?.host.pid
    },

    start() {
      if (started || stopped) return
      started = true
      launch()
    },

    sendCommand(command) {
      if (stopped || current === null || current.intentional) return false
      try {
        return current.host.writeLine(JSON.stringify({ v: 1, ...command }))
      } catch (error) {
        deps.log(`Sending ${command.type} to the host failed: ${messageOf(error)}`)
        return false
      }
    },

    restart() {
      if (stopped) return Promise.resolve()
      // Cleared by `.finally` (which runs after this assignment), not inside the async body: with no host to close, that body
      // finishes synchronously and would clear the promise before it was stored.
      restartPromise ??= (async () => {
        started = true
        attempt = 0
        cancelRestart()
        if (current !== null) await terminate(current)
        launch()
      })().finally(() => {
        restartPromise = null
      })
      return restartPromise
    },

    stop() {
      stopPromise ??= (async () => {
        stopped = true
        cancelRestart()
        if (current !== null) await terminate(current)
        setState({ state: 'stopped' })
      })()
      return stopPromise
    }
  }
}
