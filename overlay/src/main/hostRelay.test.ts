// @vitest-environment node
import { describe, expect, it } from 'vitest'
import { readFileSync } from 'node:fs'
import { INITIAL_APP_STATUS, type AppStatus } from '../shared/appStatus'
import { CATALOGUE_CHANNEL, STATE_CHANNEL, STATUS_CHANNEL } from '../shared/channels'
import { parseHostLine, type HostMessage } from '../shared/protocol'
import { createHostRelay } from './hostRelay'

function fixture(name: string): HostMessage {
  const text = readFileSync(
    new URL(`../../../tests/fixtures/protocol/${name}.json`, import.meta.url),
    'utf8'
  )
  const parsed = parseHostLine(text.trim())
  if (parsed.kind !== 'message') throw new Error(`fixture ${name} is not a message`)
  return parsed.message
}

function rig(): {
  sent: { channel: string; payload: unknown }[]
  changes: AppStatus[]
  relay: ReturnType<typeof createHostRelay>
} {
  const sent: { channel: string; payload: unknown }[] = []
  const changes: AppStatus[] = []
  const relay = createHostRelay({
    send: (channel, payload) => sent.push({ channel, payload }),
    onStatusChange: (status) => changes.push(status)
  })
  return { sent, changes, relay }
}

describe('createHostRelay', () => {
  it('starts with the initial status', () => {
    expect(rig().relay.status).toEqual(INITIAL_APP_STATUS)
  })

  it('pushes a state message to the page unchanged', () => {
    const { sent, relay } = rig()
    const state = fixture('state')

    relay.onMessage(state)

    expect(sent).toEqual([{ channel: STATE_CHANNEL, payload: state }])
  })

  it('pushes a catalogue to the page unchanged and keeps it for a page that loads later, ahead of the state', () => {
    const { sent, relay } = rig()
    const catalogue = fixture('catalogue')

    relay.onMessage(catalogue)
    relay.onMessage(fixture('state'))
    expect(sent[0]).toEqual({ channel: CATALOGUE_CHANNEL, payload: catalogue })

    sent.length = 0
    relay.sendCurrent()
    expect(sent.map((item) => item.channel)).toEqual([
      STATUS_CHANNEL,
      CATALOGUE_CHANNEL,
      STATE_CHANNEL
    ])
    expect(sent[1].payload).toBe(catalogue)
  })

  it('holds the latest catalogue for the page to ask for, and none before the host has sent one', () => {
    const { relay } = rig()
    expect(relay.catalogue).toBeNull()

    const catalogue = fixture('catalogue')
    relay.onMessage(catalogue)
    expect(relay.catalogue).toBe(catalogue)

    relay.onRunState({ state: 'restarting', inMs: 1000, attempt: 1, lastExit: 'exit code 1' })
    expect(relay.catalogue).toBe(catalogue)
  })

  it('keeps only the latest catalogue, and keeps it when the host restarts', () => {
    const { sent, relay } = rig()
    const first = fixture('catalogue')
    if (first.type !== 'catalogue') throw new Error('not a catalogue')
    const second = { ...first, classes: first.classes.slice(0, 1) }
    relay.onMessage(first)
    relay.onMessage(second)

    relay.onRunState({ state: 'restarting', inMs: 1000, attempt: 1, lastExit: 'exit code 1' })
    sent.length = 0
    relay.sendCurrent()

    expect(sent.filter((item) => item.channel === CATALOGUE_CHANNEL)).toEqual([
      { channel: CATALOGUE_CHANNEL, payload: second }
    ])
  })

  it('records the host mode from hello and the journal from status, and pushes the combined status', () => {
    const { sent, relay } = rig()

    relay.onMessage(fixture('hello'))
    relay.onMessage(fixture('status'))

    expect(relay.status.hostMode).not.toBeNull()
    expect(relay.status.status?.type).toBe('status')
    expect(sent.filter((item) => item.channel === STATUS_CHANNEL)).toHaveLength(2)
    expect(sent[sent.length - 1].payload).toEqual(relay.status)
  })

  it('hands an advice to whoever asked for it, and does not push it to the page itself', () => {
    const advices: unknown[] = []
    const sent: { channel: string; payload: unknown }[] = []
    const relay = createHostRelay({
      send: (channel, payload) => sent.push({ channel, payload }),
      onAdvice: (message) => advices.push(message)
    })
    const advice = fixture('advice')

    relay.onMessage(advice)

    expect(advices).toEqual([advice])
    expect(sent).toEqual([])
  })

  it('takes an advice without anyone to hand it to', () => {
    const { sent, relay } = rig()

    expect(() => relay.onMessage(fixture('advice'))).not.toThrow()
    expect(sent).toEqual([])
  })

  it('ignores pong', () => {
    const { sent, changes, relay } = rig()

    relay.onMessage(fixture('pong'))

    expect(sent).toEqual([])
    expect(changes).toEqual([])
  })

  it('follows the host process: running keeps no process id for the page', () => {
    const { relay } = rig()

    relay.onRunState({ state: 'running', pid: 4242 })

    expect(relay.status.run).toEqual({ state: 'running' })
  })

  it('forgets the old host status and mode when the host is restarting, but keeps the last tiles for replay', () => {
    const { sent, relay } = rig()
    relay.onRunState({ state: 'running', pid: 1 })
    relay.onMessage(fixture('hello'))
    relay.onMessage(fixture('status'))
    relay.onMessage(fixture('state'))

    relay.onRunState({ state: 'restarting', inMs: 1000, attempt: 1, lastExit: 'exit code 1' })

    expect(relay.status.status).toBeNull()
    expect(relay.status.hostMode).toBeNull()
    expect(relay.status.run).toEqual({
      state: 'restarting',
      inMs: 1000,
      attempt: 1,
      lastExit: 'exit code 1'
    })
    expect(sent[sent.length - 1].channel).toBe(STATUS_CHANNEL)

    sent.length = 0
    relay.sendCurrent()
    expect(sent.map((item) => item.channel)).toEqual([STATUS_CHANNEL, STATE_CHANNEL])
  })

  it('sends only the status to a page that loads before any state has arrived', () => {
    const { sent, relay } = rig()

    relay.sendCurrent()

    expect(sent.map((item) => item.channel)).toEqual([STATUS_CHANNEL])
  })

  it('tells the listener about every status change', () => {
    const { changes, relay } = rig()

    relay.onRunState({ state: 'starting' })
    relay.onMessage(fixture('hello'))

    expect(changes.map((change) => change.run.state)).toEqual(['starting', 'starting'])
    expect(changes[1].hostMode).not.toBeNull()
  })
})
