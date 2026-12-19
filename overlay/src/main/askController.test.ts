// @vitest-environment node
import { describe, expect, it } from 'vitest'
import type { AskView } from '../shared/ask'
import type { AdviceMessage } from '../shared/protocol'
import { fixtureAdvice, fixturePlan } from '../shared/protocolFixtures'
import { ASK_TIMEOUT_MS, createAskController } from './askController'
import type { HostCommand } from './hostSupervisor'

/** A scheduler that only runs what a test asks it to. */
function manualScheduler(): {
  setTimeout(callback: () => void, ms: number): unknown
  clearTimeout(handle: unknown): void
  fire(): void
  readonly pending: number
} {
  const timers = new Map<number, () => void>()
  let next = 0
  return {
    setTimeout(callback) {
      timers.set(++next, callback)
      return next
    },
    clearTimeout(handle) {
      timers.delete(handle as number)
    },
    fire() {
      const due = [...timers.values()]
      timers.clear()
      for (const callback of due) callback()
    },
    get pending() {
      return timers.size
    }
  }
}

function setup(hostRunning = true): {
  controller: ReturnType<typeof createAskController>
  sent: HostCommand[]
  pushed: AskView[]
  scheduler: ReturnType<typeof manualScheduler>
  logged: string[]
} {
  const sent: HostCommand[] = []
  const pushed: AskView[] = []
  const logged: string[] = []
  const scheduler = manualScheduler()
  const controller = createAskController({
    sendCommand: (command) => {
      if (!hostRunning) return false
      sent.push(command)
      return true
    },
    push: (view) => pushed.push(view),
    scheduler,
    log: (message) => logged.push(message)
  })
  return { controller, sent, pushed, scheduler, logged }
}

describe('the ask controller', () => {
  it('asks the host with a new id and tells the page it is working', () => {
    const { controller, sent, pushed } = setup()

    controller.ask()

    expect(sent).toEqual([{ type: 'ask', id: 1 }])
    expect(pushed).toEqual([{ phase: 'asking', id: 1 }])
    expect(controller.view).toEqual({ phase: 'asking', id: 1 })
  })

  it('does not ask again while an ask is being worked out', () => {
    const { controller, sent, pushed } = setup()

    controller.ask()
    controller.ask()
    controller.ask()

    expect(sent).toHaveLength(1)
    expect(pushed).toHaveLength(1)
  })

  it('shows the answer that carries the id it asked with, and then asks again with a new id', () => {
    const { controller, sent, pushed } = setup()
    controller.ask()

    controller.onAdvice({ ...fixtureAdvice('advice'), id: 1 })
    controller.ask()

    expect(pushed[1]).toMatchObject({ phase: 'answered', message: { id: 1, status: 'answer' } })
    expect(sent.map((command) => command.id)).toEqual([1, 2])
    expect(controller.view).toEqual({ phase: 'asking', id: 2 })
  })

  it('shows a reason the host gave for having no answer as an answer, for the page to word', () => {
    const { controller, pushed } = setup()
    controller.ask()

    controller.onAdvice({ ...fixtureAdvice('advice-busy'), id: 1 })

    expect(pushed[1]).toMatchObject({ phase: 'answered', message: { status: 'busy' } })
  })

  it('ignores an answer to an ask it is not waiting for', () => {
    const { controller, pushed } = setup()
    controller.ask()

    controller.onAdvice({ ...fixtureAdvice('advice'), id: 99 })
    expect(pushed).toEqual([{ phase: 'asking', id: 1 }])

    const idle = setup()
    idle.controller.onAdvice({ ...fixtureAdvice('advice'), id: 1 })
    expect(idle.pushed).toEqual([])
  })

  it('says so at once when there is no host to ask, and can be asked again', () => {
    const { controller, sent, pushed } = setup(false)

    controller.ask()
    controller.ask()

    expect(sent).toEqual([])
    expect(pushed).toHaveLength(2)
    expect(pushed[0]).toMatchObject({ phase: 'failed' })
    expect(JSON.stringify(pushed[0])).toContain('not running')
  })

  it('gives up on an answer that never comes, and ignores it if it comes later', () => {
    const { controller, pushed, scheduler } = setup()
    controller.ask()

    scheduler.fire()
    controller.onAdvice({ ...fixtureAdvice('advice'), id: 1 })

    expect(pushed).toHaveLength(2)
    expect(pushed[1]).toMatchObject({ phase: 'failed' })
    expect(JSON.stringify(pushed[1])).toContain('no answer')
    expect(ASK_TIMEOUT_MS).toBeGreaterThan(3000)
  })

  it('stops waiting for the timeout once it has the answer', () => {
    const { controller, scheduler } = setup()
    controller.ask()
    expect(scheduler.pending).toBe(1)

    controller.onAdvice({ ...fixtureAdvice('advice'), id: 1 })

    expect(scheduler.pending).toBe(0)
  })

  it('says the host stopped when it does so with an ask outstanding, and says nothing otherwise', () => {
    const waiting = setup()
    waiting.controller.ask()
    waiting.controller.hostStopped()
    expect(waiting.pushed[1]).toMatchObject({ phase: 'failed' })
    expect(JSON.stringify(waiting.pushed[1])).toContain('stopped')
    expect(waiting.scheduler.pending).toBe(0)

    const idle = setup()
    idle.controller.hostStopped()
    expect(idle.pushed).toEqual([])
  })

  /** The golden answer, saying that a party plan follows. */
  const planFollowing = (id: number): AdviceMessage => {
    const message = fixtureAdvice('advice')
    if (message.advice === null) throw new Error('the fixture has no advice')
    return { ...message, id, advice: { ...message.advice, planFollows: true } }
  }

  it('shows the party plan with the answer that said one would follow', () => {
    const { controller, pushed, scheduler } = setup()
    controller.ask()
    controller.onAdvice(planFollowing(1))
    expect(scheduler.pending).toBe(1)

    controller.onPlan({ ...fixturePlan(), id: 1 })

    expect(pushed.at(-1)).toMatchObject({ phase: 'answered', plan: { mode: 'selection' } })
    expect(scheduler.pending).toBe(0)
  })

  it('stops waiting when the host says there is no plan, stops, or never sends one', () => {
    const endings: ((asked: ReturnType<typeof setup>) => void)[] = [
      (asked) => asked.controller.onPlan({ ...fixturePlan('plan-none'), id: 1 }),
      (asked) => asked.controller.hostStopped(),
      (asked) => asked.scheduler.fire()
    ]
    for (const end of endings) {
      const asked = setup()
      asked.controller.ask()
      asked.controller.onAdvice(planFollowing(1))

      end(asked)

      expect(asked.pushed.at(-1)).toMatchObject({ phase: 'answered', plan: null })
      expect(asked.scheduler.pending).toBe(0)
    }
  })

  it('drops a plan it is not waiting for: another ask’s, or one nothing said would come', () => {
    const { controller, pushed } = setup()
    controller.ask()
    controller.onAdvice(planFollowing(1))
    controller.onPlan({ ...fixturePlan(), id: 99 })
    expect(pushed.at(-1)).not.toHaveProperty('plan')

    controller.ask()
    controller.onPlan({ ...fixturePlan(), id: 1 })
    controller.onAdvice({ ...fixtureAdvice('advice'), id: 2 })
    controller.onPlan({ ...fixturePlan(), id: 2 })

    expect(pushed.at(-1)).toMatchObject({ phase: 'answered' })
    expect(pushed.at(-1)).not.toHaveProperty('plan')
  })

  it('asks again while a plan is still being waited for, and forgets that one', () => {
    const { controller, sent, scheduler } = setup()
    controller.ask()
    controller.onAdvice(planFollowing(1))

    controller.ask()

    expect(sent).toHaveLength(2)
    expect(scheduler.pending).toBe(1)
  })

  it('hands a page that loads later what it last showed, and nothing when there is nothing to show', () => {
    const { controller, pushed } = setup()
    controller.sendCurrent()
    expect(pushed).toEqual([])

    controller.ask()
    controller.onAdvice({ ...fixtureAdvice('advice'), id: 1 })
    pushed.length = 0
    controller.sendCurrent()

    expect(pushed).toEqual([expect.objectContaining({ phase: 'answered' })])
  })

  it('keeps going when the page cannot be reached', () => {
    const controller = createAskController({
      sendCommand: () => true,
      push: () => {
        throw new Error('the page is gone')
      },
      scheduler: manualScheduler(),
      log: () => undefined
    })

    expect(() => controller.ask()).not.toThrow()
  })
})
