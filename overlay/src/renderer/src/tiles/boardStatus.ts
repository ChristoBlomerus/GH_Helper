import { describeStatus, type AppStatus } from '../../../shared/appStatus'

export interface BoardStatusLine {
  text: string
  /** `warn` when something needs the user's attention (no journal folder, host restarting, rules missing, journal quiet). */
  tone: 'ok' | 'warn'
  /** The host's run state, or `waiting` before the main process has pushed any status; the page marks the line with it. */
  runState: AppStatus['run']['state'] | 'waiting'
}

const WARN_RUN_STATES: readonly AppStatus['run']['state'][] = ['idle', 'restarting', 'stopped']

/** The one line the Board tile keeps under its data: what the overlay follows, and what is wrong when something is. */
export function describeBoardStatus(status: AppStatus | null, quiet: boolean): BoardStatusLine {
  if (status === null) return { text: 'Waiting for the host…', tone: 'ok', runState: 'waiting' }
  const runState = status.run.state
  if (quiet) {
    return {
      text: 'No new journal lines for over a minute. Is the game paused or closed?',
      tone: 'warn',
      runState
    }
  }
  const failed =
    runState === 'running' &&
    status.status !== null &&
    (status.status.error !== null || status.status.rules.state === 'missing')
  const warn = WARN_RUN_STATES.includes(runState) || failed
  return { text: describeStatus(status), tone: warn ? 'warn' : 'ok', runState }
}
