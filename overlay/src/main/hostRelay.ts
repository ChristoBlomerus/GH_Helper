import { INITIAL_APP_STATUS, type AppStatus } from '../shared/appStatus'
import { STATE_CHANNEL, STATUS_CHANNEL } from '../shared/channels'
import type { AdviceMessage, HostMessage, StateMessage } from '../shared/protocol'
import type { HostRunState } from './hostSupervisor'

export interface RelayDeps {
  /** Pushes to the overlay page (a no-op when the page is gone). */
  send(channel: string, payload: unknown): void
  /** Called whenever the combined status changes, so the tray's status line can follow. */
  onStatusChange?(status: AppStatus): void
  /** The host's answer to an `ask`. It is one answer to one question, so it is not kept or pushed here: whoever asked decides what the page shows. */
  onAdvice?(message: AdviceMessage): void
}

export interface HostRelay {
  readonly status: AppStatus
  onMessage(message: HostMessage): void
  onRunState(state: HostRunState): void
  /** Pushes the latest status and tiles again; used when the page (re)loads, so it never starts blank. */
  sendCurrent(): void
}

/**
 * Passes what the supervisor has validated on to the page, and keeps the latest state and status so a page that loads later
 * gets them at once. When the host restarts, its old status is forgotten (it would be misleading) but the last tiles stay on screen.
 */
export function createHostRelay(deps: RelayDeps): HostRelay {
  let status: AppStatus = INITIAL_APP_STATUS
  let latestState: StateMessage | null = null

  const setStatus = (next: AppStatus): void => {
    status = next
    deps.send(STATUS_CHANNEL, status)
    deps.onStatusChange?.(status)
  }

  return {
    get status() {
      return status
    },

    onMessage(message) {
      switch (message.type) {
        case 'hello':
          setStatus({ ...status, hostMode: message.mode })
          break
        case 'status':
          setStatus({ ...status, status: message })
          break
        case 'state':
          latestState = message
          deps.send(STATE_CHANNEL, message)
          break
        case 'pong':
          break
        case 'advice':
          deps.onAdvice?.(message)
          break
        default: {
          // A new message type in the protocol must be handled here (or ignored on purpose); this makes the compiler insist.
          const unhandled: never = message
          return unhandled
        }
      }
    },

    onRunState(state) {
      const run = state.state === 'running' ? ({ state: 'running' } as const) : state
      const hostChanged = state.state !== 'running'
      setStatus({
        run,
        hostMode: hostChanged ? null : status.hostMode,
        status: hostChanged ? null : status.status
      })
    },

    sendCurrent() {
      deps.send(STATUS_CHANNEL, status)
      if (latestState !== null) deps.send(STATE_CHANNEL, latestState)
    }
  }
}
