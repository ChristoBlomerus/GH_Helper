import { IDLE_ASK, type AskView } from '../shared/ask'
import type { AdviceMessage, PlanMessage } from '../shared/protocol'
import type { HostCommand, Scheduler } from './hostSupervisor'

/**
 * How long the overlay waits for an answer before it says there is none. The host's own budget is 3 s, split between the characters it
 * advises, and a forecast under way finishes before it looks at the clock; this is well past all that, so only a host that is stuck or has
 * lost the question gets here.
 */
export const ASK_TIMEOUT_MS = 20_000

/** How long it waits for a party plan the answer said would follow. The host gives a plan 10 s, and says so when there is none. */
export const PLAN_TIMEOUT_MS = 30_000

export interface AskControllerDeps {
  /** Sends a command to the host; false when there is no host to send it to. */
  sendCommand(command: HostCommand): boolean
  /** Pushes what the Ask tile shows to the page (a no-op when the page is gone). */
  push(view: AskView): void
  scheduler: Pick<Scheduler, 'setTimeout' | 'clearTimeout'>
  log(message: string): void
}

export interface AskController {
  /** What the page shows now. */
  readonly view: AskView
  /** The key was pressed. Does nothing while an earlier ask is still being worked out: one at a time, as the host answers them. */
  ask(): void
  /** The host's answer. One that is not to the ask being waited for (a late one, after the timeout) is dropped. */
  onAdvice(message: AdviceMessage): void
  /** The party's plan after an answer. One that is not to the answer being shown is dropped. */
  onPlan(message: PlanMessage): void
  /** The host went away: an ask outstanding will not be answered. */
  hostStopped(): void
  /** Pushes the current view again, for a page that loads later; nothing while there is nothing to show. */
  sendCurrent(): void
}

/**
 * The question "what should I do next?" and where it has got to (docs/phase-3-plan.md, P3-M6). The hotkey is global, so the main process
 * owns the question: it sends the host an `ask` with a new id, shows "working" at once, and shows the `advice` that carries the same id,
 * or why there is none. It is never left showing "working": the host stopping, no host, or no answer in time each end it.
 */
export function createAskController(deps: AskControllerDeps): AskController {
  let view: AskView = IDLE_ASK
  let lastId = 0
  let timer: unknown = null

  const clearTimer = (): void => {
    if (timer !== null) {
      deps.scheduler.clearTimeout(timer)
      timer = null
    }
  }

  /** The page being gone must not stop the question from being answered. */
  const show = (next: AskView): void => {
    view = next
    try {
      deps.push(next)
    } catch (error) {
      deps.log(
        `Showing the answer to the page failed: ${error instanceof Error ? error.message : String(error)}`
      )
    }
  }

  /** The answer on show is waiting for its party plan. */
  const awaitingPlan = (): boolean =>
    view.phase === 'answered' && view.plan === undefined && !!view.message.advice?.planFollows

  /** Ends the wait for a plan with what came: the plan, or null for none. */
  const planned = (plan: PlanMessage['plan']): void => {
    if (view.phase !== 'answered') return
    clearTimer()
    show({ ...view, plan })
  }

  const fail = (reason: string): void => {
    clearTimer()
    show({ phase: 'failed', reason })
  }

  return {
    get view() {
      return view
    },

    ask() {
      if (view.phase === 'asking') return
      // A plan still being waited for belongs to the last question, which this one replaces.
      clearTimer()
      const id = ++lastId
      if (!deps.sendCommand({ type: 'ask', id })) {
        fail('The host is not running, so there is nothing to ask. See the tray menu for why.')
        return
      }
      show({ phase: 'asking', id })
      timer = deps.scheduler.setTimeout(() => {
        timer = null
        if (view.phase === 'asking' && view.id === id) {
          fail('The host gave no answer in time. Press the key again.')
        }
      }, ASK_TIMEOUT_MS)
    },

    onAdvice(message) {
      if (view.phase !== 'asking' || view.id !== message.id) return
      clearTimer()
      show({ phase: 'answered', message })
      if (awaitingPlan()) {
        timer = deps.scheduler.setTimeout(() => {
          timer = null
          if (awaitingPlan()) planned(null)
        }, PLAN_TIMEOUT_MS)
      }
    },

    onPlan(message) {
      if (view.phase !== 'answered' || view.message.id !== message.id || !awaitingPlan()) return
      planned(message.plan)
    },

    hostStopped() {
      if (view.phase === 'asking')
        fail('The host stopped before it answered. It starts again by itself.')
      else if (awaitingPlan()) planned(null)
    },

    sendCurrent() {
      if (view.phase !== 'idle') deps.push(view)
    }
  }
}
