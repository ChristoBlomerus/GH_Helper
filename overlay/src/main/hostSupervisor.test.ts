// @vitest-environment node
import { beforeEach, describe, expect, it } from 'vitest'
import type { HostMessage } from '../shared/protocol'
import {
  HEALTHY_AFTER_MS,
  RESTART_DELAYS_MS,
  createHostSupervisor,
  type HostChild,
  type HostRunState,
  type SpawnHandlers,
  type SupervisorDeps
} from './hostSupervisor'
import type { HostLaunch } from './hostLaunch'

const HELLO = '{"v":1,"type":"hello","host":"0.1.0","mode":"replay"}'
const PONG = '{"v":1,"type":"pong","id":3}'
const LAUNCH: HostLaunch = {
  kind: 'launch',
  command: 'host.exe',
  args: ['replay', '--journal', 'j.ndjson']
}

class FakeScheduler {
  now = 0
  private nextId = 1
  private timers = new Map<number, { at: number; callback: () => void }>()

  setTimeout = (callback: () => void, ms: number): number => {
    const id = this.nextId++
    this.timers.set(id, { at: this.now + ms, callback })
    return id
  }

  clearTimeout = (handle: unknown): void => {
    this.timers.delete(handle as number)
  }

  get pending(): number {
    return this.timers.size
  }

  /** Moves time forward, running every timer that comes due on the way, earliest first. */
  advance(ms: number): void {
    const end = this.now + ms
    for (;;) {
      const due = [...this.timers.entries()]
        .filter(([, t]) => t.at <= end)
        .sort((a, b) => a[1].at - b[1].at)[0]
      if (!due) break
      this.timers.delete(due[0])
      this.now = due[1].at
      due[1].callback()
    }
    this.now = end
  }
}

class FakeHost implements HostChild {
  inputEnded = false
  killed = false
  written: string[] = []
  constructor(
    readonly pid: number,
    readonly handlers: SpawnHandlers
  ) {}

  endInput(): void {
    this.inputEnded = true
  }

  kill(): void {
    this.killed = true
  }

  writeLine(line: string): boolean {
    this.written.push(line)
    return true
  }

  line(text: string): void {
    this.handlers.onLine(text)
  }

  exit(code: number | null, signal: string | null = null): void {
    this.handlers.onExit(code, signal)
  }
}

interface Rig {
  scheduler: FakeScheduler
  hosts: FakeHost[]
  messages: HostMessage[]
  states: HostRunState[]
  logs: string[]
  stderr: string[]
  launch: HostLaunch
  throwOnSpawn: boolean
  throwOnResolve: boolean
  throwInMessage: boolean
  throwInRunning: boolean
  supervisor: ReturnType<typeof createHostSupervisor>
  last: () => FakeHost
}

function rig(): Rig {
  const scheduler = new FakeScheduler()
  const hosts: FakeHost[] = []
  const state: Rig = {
    scheduler,
    hosts,
    messages: [],
    states: [],
    logs: [],
    stderr: [],
    launch: LAUNCH,
    throwOnSpawn: false,
    throwOnResolve: false,
    throwInMessage: false,
    throwInRunning: false,
    supervisor: undefined as never,
    last: () => hosts[hosts.length - 1]
  }
  const deps: SupervisorDeps = {
    resolveLaunch: () => {
      if (state.throwOnResolve) throw new Error('settings unreadable')
      return state.launch
    },
    spawn: (_launch, handlers) => {
      if (state.throwOnSpawn) throw new Error('spawn ENOENT')
      const host = new FakeHost(1000 + hosts.length, handlers)
      hosts.push(host)
      return host
    },
    scheduler,
    log: (message) => state.logs.push(message),
    onMessage: (message) => {
      if (state.throwInMessage) throw new Error('relay broke')
      state.messages.push(message)
    },
    onStderr: (text) => state.stderr.push(text),
    onRunState: (next) => {
      if (state.throwInRunning && next.state === 'running') throw new Error('tray broke')
      state.states.push(next)
    }
  }
  state.supervisor = createHostSupervisor(deps)
  return state
}

let r: Rig
beforeEach(() => {
  r = rig()
})

describe('starting', () => {
  it('starts the host with the resolved command and reports running', () => {
    r.supervisor.start()

    expect(r.hosts).toHaveLength(1)
    expect(r.states.map((s) => s.state)).toEqual(['starting', 'running'])
    expect(r.supervisor.state).toMatchObject({ state: 'running', pid: 1000 })
    expect(r.supervisor.pid).toBe(1000)
  })

  it('stays idle while there is nothing to follow, and says why', () => {
    r.launch = { kind: 'idle', reason: 'no-journal-folder' }

    r.supervisor.start()

    expect(r.hosts).toHaveLength(0)
    expect(r.supervisor.state).toEqual({ state: 'idle', reason: 'no-journal-folder' })
  })

  it('starts once an idle supervisor is restarted with something to follow', async () => {
    r.launch = { kind: 'idle', reason: 'no-journal-folder' }
    r.supervisor.start()
    r.launch = LAUNCH

    await r.supervisor.restart()

    expect(r.hosts).toHaveLength(1)
    expect(r.supervisor.state.state).toBe('running')
  })

  it('does not start a second host if started twice', () => {
    r.supervisor.start()
    r.supervisor.start()

    expect(r.hosts).toHaveLength(1)
  })
})

describe('what the host says', () => {
  it('forwards valid messages in order', () => {
    r.supervisor.start()

    r.last().line(HELLO)
    r.last().line(PONG)

    expect(r.messages.map((m) => m.type)).toEqual(['hello', 'pong'])
  })

  it('logs an invalid line and drops it, then carries on', () => {
    r.supervisor.start()

    r.last().line('this is not json')
    r.last().line('{"v":1,"type":"pong"}')
    r.last().line(HELLO)

    expect(r.messages.map((m) => m.type)).toEqual(['hello'])
    expect(r.logs).toHaveLength(2)
    expect(r.logs[0]).toContain('not JSON')
    expect(r.logs[1]).toContain('pong')
  })

  it('ignores a message type it does not know, without logging', () => {
    r.supervisor.start()

    r.last().line('{"v":1,"type":"telemetry"}')

    expect(r.messages).toHaveLength(0)
    expect(r.logs).toHaveLength(0)
  })

  it('stops logging invalid lines after twenty, saying so once', () => {
    r.supervisor.start()

    for (let i = 0; i < 100; i++) r.last().line('garbage')

    expect(r.logs).toHaveLength(21)
    expect(r.logs[20]).toContain('further invalid lines')
  })

  it('passes the host log text on untouched', () => {
    r.supervisor.start()

    r.last().handlers.onStderr('something happened\n')

    expect(r.stderr).toEqual(['something happened\n'])
  })
})

describe('commands to the host', () => {
  it('writes a command to the running host as one protocol line', () => {
    r.supervisor.start()

    const sent = r.supervisor.sendCommand({ type: 'ask', id: 7 })

    expect(sent).toBe(true)
    expect(r.last().written).toEqual(['{"v":1,"type":"ask","id":7}'])
  })

  it('says it could not when there is no host running, and writes nothing', () => {
    r.launch = { kind: 'idle', reason: 'no-journal-folder' }
    r.supervisor.start()

    expect(r.supervisor.sendCommand({ type: 'ask', id: 1 })).toBe(false)
  })

  it('says it could not when the host has died and not yet been started again', () => {
    r.supervisor.start()
    const host = r.last()
    host.exit(1)

    expect(r.supervisor.sendCommand({ type: 'ask', id: 1 })).toBe(false)
    expect(host.written).toEqual([])
  })

  it('says it could not when the host cannot be written to, and never throws', () => {
    r.supervisor.start()
    r.last().writeLine = () => {
      throw new Error('EPIPE')
    }

    expect(r.supervisor.sendCommand({ type: 'ask', id: 1 })).toBe(false)
    expect(r.logs.join('\n')).toContain('EPIPE')
  })
})

describe('when the host dies', () => {
  it('restarts after 1 s, then 2, 5, 10 and 30, staying at 30', () => {
    r.supervisor.start()
    const waited: number[] = []

    for (let crash = 0; crash < 7; crash++) {
      r.last().exit(1)
      const state = r.supervisor.state
      if (state.state !== 'restarting') throw new Error(`expected restarting, got ${state.state}`)
      waited.push(state.inMs)
      r.scheduler.advance(state.inMs)
    }

    expect(waited).toEqual([1000, 2000, 5000, 10000, 30000, 30000, 30000])
    expect(RESTART_DELAYS_MS).toEqual([1000, 2000, 5000, 10000, 30000])
    expect(r.hosts).toHaveLength(8)
  })

  it('does not start the next host before the delay is over', () => {
    r.supervisor.start()
    r.last().exit(1)

    r.scheduler.advance(999)
    expect(r.hosts).toHaveLength(1)
    r.scheduler.advance(1)
    expect(r.hosts).toHaveLength(2)
  })

  it('says what happened and which restart this is', () => {
    r.supervisor.start()

    r.last().exit(137)

    expect(r.supervisor.state).toEqual({
      state: 'restarting',
      inMs: 1000,
      attempt: 1,
      lastExit: 'exit code 137'
    })
  })

  it('names the signal when there is no exit code', () => {
    r.supervisor.start()

    r.last().exit(null, 'SIGKILL')

    expect(r.supervisor.state).toMatchObject({ lastExit: 'signal SIGKILL' })
  })

  it('goes back to 1 s once the host has run healthily for a minute', () => {
    r.supervisor.start()
    r.last().exit(1)
    r.scheduler.advance(1000)
    r.last().exit(1)
    r.scheduler.advance(2000)
    r.scheduler.advance(HEALTHY_AFTER_MS)

    r.last().exit(1)

    expect(r.supervisor.state).toMatchObject({ state: 'restarting', inMs: 1000, attempt: 1 })
  })

  it('keeps climbing if the host died a moment before it would have counted as healthy', () => {
    r.supervisor.start()
    r.last().exit(1)
    r.scheduler.advance(1000)
    r.scheduler.advance(HEALTHY_AFTER_MS - 1)

    r.last().exit(1)

    expect(r.supervisor.state).toMatchObject({ state: 'restarting', inMs: 2000, attempt: 2 })
  })

  it('does not restart a host that finished by itself with code 0 (an instant replay)', () => {
    r.supervisor.start()

    r.last().exit(0)
    r.scheduler.advance(120_000)

    expect(r.supervisor.state).toEqual({ state: 'finished' })
    expect(r.hosts).toHaveLength(1)
  })

  it('treats a program that will not even start like a crash', () => {
    r.throwOnSpawn = true

    r.supervisor.start()

    expect(r.supervisor.state).toMatchObject({
      state: 'restarting',
      inMs: 1000,
      lastExit: 'spawn ENOENT'
    })
    r.throwOnSpawn = false
    r.scheduler.advance(1000)
    expect(r.supervisor.state.state).toBe('running')
  })

  it('treats a spawn error reported by the process the same way', () => {
    r.supervisor.start()

    r.last().handlers.onError(new Error('spawn EACCES'))

    expect(r.supervisor.state).toMatchObject({ state: 'restarting', lastExit: 'spawn EACCES' })
  })

  it('counts an error followed by an exit of the same process once', () => {
    r.supervisor.start()
    const host = r.last()

    host.handlers.onError(new Error('boom'))
    host.exit(1)

    expect(r.supervisor.state).toMatchObject({ inMs: 1000, attempt: 1 })
    r.scheduler.advance(1000)
    expect(r.hosts).toHaveLength(2)
  })

  it('ignores anything a dead host still says', () => {
    r.supervisor.start()
    const dead = r.last()
    dead.exit(1)
    r.scheduler.advance(1000)

    dead.line(HELLO)
    dead.exit(1)

    expect(r.messages).toHaveLength(0)
    expect(r.supervisor.state.state).toBe('running')
  })
})

describe('restart (the settings changed)', () => {
  it('closes the old host politely and starts a new one at once, without a delay', async () => {
    r.supervisor.start()
    const old = r.last()

    const done = r.supervisor.restart()
    expect(old.inputEnded).toBe(true)
    expect(old.killed).toBe(false)
    old.exit(0)
    await done

    expect(r.hosts).toHaveLength(2)
    expect(r.supervisor.state.state).toBe('running')
  })

  it('kills the old host if it has not left within 2 s', async () => {
    r.supervisor.start()
    const old = r.last()

    const done = r.supervisor.restart()
    r.scheduler.advance(1999)
    expect(old.killed).toBe(false)
    r.scheduler.advance(1)
    expect(old.killed).toBe(true)
    old.exit(null, 'SIGTERM')
    await done

    expect(r.hosts).toHaveLength(2)
  })

  it('forgets the failures so far', async () => {
    r.supervisor.start()
    r.last().exit(1)
    r.scheduler.advance(1000)
    r.last().exit(1)
    r.scheduler.advance(2000)

    const done = r.supervisor.restart()
    r.last().exit(0)
    await done
    r.last().exit(1)

    expect(r.supervisor.state).toMatchObject({ state: 'restarting', inMs: 1000, attempt: 1 })
  })

  it('starts straight away if the host is waiting to be restarted', async () => {
    r.supervisor.start()
    r.last().exit(1)

    await r.supervisor.restart()

    expect(r.hosts).toHaveLength(2)
    expect(r.scheduler.pending).toBe(0)
  })
})

describe('overlapping and failing calls', () => {
  it('two restarts at once start exactly one new host and leave none behind', async () => {
    r.supervisor.start()
    const old = r.last()

    const first = r.supervisor.restart()
    const second = r.supervisor.restart()
    old.exit(0)
    await Promise.all([first, second])

    expect(r.hosts).toHaveLength(2)
    expect(old.inputEnded).toBe(true)
    expect(r.supervisor.pid).toBe(r.last().pid)
    expect(r.scheduler.pending).toBe(0)
  })

  it('a second restart while the first host is being killed still ends with a single new host', async () => {
    r.supervisor.start()
    const old = r.last()

    const first = r.supervisor.restart()
    r.scheduler.advance(1000)
    const second = r.supervisor.restart()
    r.scheduler.advance(1000)
    expect(old.killed).toBe(true)
    old.exit(null, 'SIGTERM')
    await Promise.all([first, second])

    expect(r.hosts).toHaveLength(2)
  })

  it('a restart followed by stop starts nothing and finishes', async () => {
    r.supervisor.start()
    const old = r.last()

    const restarting = r.supervisor.restart()
    const stopping = r.supervisor.stop()
    old.exit(0)
    await Promise.all([restarting, stopping])

    expect(r.hosts).toHaveLength(1)
    expect(r.supervisor.state).toEqual({ state: 'stopped' })
  })

  it('treats a live host that exits with code 0 as a crash, since only a replay is meant to end', () => {
    r.launch = { kind: 'launch', command: 'host.exe', args: ['live', '--journal-dir', 'D:\\j'] }
    r.supervisor.start()

    r.last().exit(0)

    expect(r.supervisor.state).toMatchObject({ state: 'restarting', lastExit: 'exit code 0' })
  })

  it('survives a launch decision that throws, and tries again later', () => {
    r.supervisor.start()
    r.last().exit(1)
    r.throwOnResolve = true

    expect(() => r.scheduler.advance(1000)).not.toThrow()

    expect(r.supervisor.state).toMatchObject({
      state: 'restarting',
      lastExit: 'settings unreadable'
    })
    r.throwOnResolve = false
    r.scheduler.advance(2000)
    expect(r.supervisor.state.state).toBe('running')
  })

  it('does not lose a running host when the listener for its state throws', () => {
    r.throwInRunning = true

    expect(() => r.supervisor.start()).not.toThrow()

    expect(r.supervisor.pid).toBe(1000)
    expect(r.hosts).toHaveLength(1)
    expect(r.logs.join('\n')).toContain('tray broke')
    r.scheduler.advance(120_000)
    expect(r.hosts).toHaveLength(1)
  })

  it('keeps going when the listener for a message throws, and logs it', () => {
    r.supervisor.start()
    r.throwInMessage = true

    expect(() => r.last().line(HELLO)).not.toThrow()

    expect(r.logs.join('\n')).toContain('relay broke')
    r.throwInMessage = false
    r.last().line(PONG)
    expect(r.messages).toHaveLength(1)
  })

  it('logs a line that was too long, counting it with the other invalid lines', () => {
    r.supervisor.start()

    r.last().handlers.onOversize()

    expect(r.logs.join('\n')).toContain('longer than the limit')
  })
})

describe('stop (quitting)', () => {
  it('closes the host input and finishes when it exits', async () => {
    r.supervisor.start()
    const host = r.last()

    const done = r.supervisor.stop()
    expect(host.inputEnded).toBe(true)
    host.exit(0)
    await done

    expect(r.supervisor.state).toEqual({ state: 'stopped' })
    expect(host.killed).toBe(false)
  })

  it('kills a host that has not left after 2 s, and finishes', async () => {
    r.supervisor.start()
    const host = r.last()

    const done = r.supervisor.stop()
    r.scheduler.advance(2000)
    await done

    expect(host.killed).toBe(true)
    expect(r.supervisor.state).toEqual({ state: 'stopped' })
  })

  it('does not restart a host that exits because it was told to stop', async () => {
    r.supervisor.start()
    const done = r.supervisor.stop()

    r.last().exit(1)
    await done
    r.scheduler.advance(120_000)

    expect(r.hosts).toHaveLength(1)
    expect(r.scheduler.pending).toBe(0)
  })

  it('cancels a pending restart', async () => {
    r.supervisor.start()
    r.last().exit(1)

    await r.supervisor.stop()
    r.scheduler.advance(120_000)

    expect(r.hosts).toHaveLength(1)
    expect(r.supervisor.state).toEqual({ state: 'stopped' })
  })

  it('is safe to call twice and before anything was started', async () => {
    await r.supervisor.stop()
    await r.supervisor.stop()

    expect(r.supervisor.state).toEqual({ state: 'stopped' })
  })

  it('refuses to start again afterwards', async () => {
    await r.supervisor.stop()

    r.supervisor.start()

    expect(r.hosts).toHaveLength(0)
  })
})
