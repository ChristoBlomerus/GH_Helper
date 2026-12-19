// @vitest-environment node
import { readFileSync } from 'node:fs'
import { describe, expect, it, vi } from 'vitest'
import { INITIAL_APP_STATUS } from '../shared/appStatus'
import type { CardSharing } from '../shared/cardSharing'
import {
  ASK_CHANNEL,
  CARD_SHARING_CHANNEL,
  CARD_SHARING_GET_CHANNEL,
  CARD_SHARING_SET_CHANNEL,
  CATALOGUE_CHANNEL,
  CATALOGUE_GET_CHANNEL,
  COMMAND_CHANNEL,
  DISPLAY_CHANNEL,
  DISPLAY_GET_CHANNEL,
  LAYOUT_GET_CHANNEL,
  LAYOUT_SAVE_CHANNEL,
  STATE_CHANNEL,
  STATUS_CHANNEL
} from '../shared/channels'
import { EMPTY_LAYOUT_FILE, type LayoutFile } from '../shared/layout'
import { OVERLAY_MODE_CHANNEL } from '../shared/overlayMode'
import { createBridge, type IpcLike } from './bridge'

class FakeIpc implements IpcLike {
  readonly listeners = new Map<string, Set<(event: unknown, value: unknown) => void>>()
  on(channel: string, listener: (event: unknown, value: unknown) => void): void {
    const set = this.listeners.get(channel) ?? new Set()
    set.add(listener)
    this.listeners.set(channel, set)
  }
  removeListener(channel: string, listener: (event: unknown, value: unknown) => void): void {
    this.listeners.get(channel)?.delete(listener)
  }
  emit(channel: string, value: unknown): void {
    for (const listener of this.listeners.get(channel) ?? []) listener({}, value)
  }
  count(channel: string): number {
    return this.listeners.get(channel)?.size ?? 0
  }
  /** What invoke answers, by channel; a function throws or returns. */
  readonly answers = new Map<string, unknown>()
  readonly invoked: { channel: string; args: unknown[] }[] = []
  async invoke(channel: string, ...args: unknown[]): Promise<unknown> {
    this.invoked.push({ channel, args })
    const answer = this.answers.get(channel)
    if (answer instanceof Error) throw answer
    return answer
  }
}

const LAYOUT: LayoutFile = {
  v: 1,
  displays: {
    '1920x1080@1': {
      tiles: [{ id: 'board', x: 8, y: 16, w: 336, h: 128 }],
      hidden: ['deck']
    }
  }
}

const stateMessage: unknown = JSON.parse(
  readFileSync(new URL('../../../tests/fixtures/protocol/state.json', import.meta.url), 'utf8')
)

const catalogueMessage: unknown = JSON.parse(
  readFileSync(new URL('../../../tests/fixtures/protocol/catalogue.json', import.meta.url), 'utf8')
)

const adviceMessage: unknown = JSON.parse(
  readFileSync(new URL('../../../tests/fixtures/protocol/advice.json', import.meta.url), 'utf8')
)

describe('createBridge', () => {
  it('offers exactly these calls, nothing generic', () => {
    expect(Object.keys(createBridge(new FakeIpc()))).toEqual([
      'onMode',
      'onState',
      'onStatus',
      'onCatalogue',
      'onDisplay',
      'onCommand',
      'onAsk',
      'onCardSharing',
      'getCardSharing',
      'setCardSharing',
      'getCatalogue',
      'getDisplay',
      'getLayout',
      'saveLayout'
    ])
  })

  it('getCatalogue returns the catalogue main holds, or null when there is none, the answer is wrong or the call fails', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(CATALOGUE_GET_CHANNEL, catalogueMessage)
    expect(await createBridge(ipc).getCatalogue()).toEqual(catalogueMessage)

    ipc.answers.set(CATALOGUE_GET_CHANNEL, null)
    expect(await createBridge(ipc).getCatalogue()).toBeNull()

    ipc.answers.set(CATALOGUE_GET_CHANNEL, { v: 1, type: 'catalogue', classes: [{ classId: 'x' }] })
    expect(await createBridge(ipc).getCatalogue()).toBeNull()

    ipc.answers.set(CATALOGUE_GET_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).getCatalogue()).toBeNull()
  })

  it('passes a valid card sharing view on and drops anything else', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onCardSharing(callback)

    ipc.emit(CARD_SHARING_CHANNEL, { mode: 'all', canChoose: true })
    ipc.emit(CARD_SHARING_CHANNEL, { mode: 'everyone', canChoose: true })
    ipc.emit(CARD_SHARING_CHANNEL, { mode: 'none' })
    ipc.emit(CARD_SHARING_CHANNEL, 'all')

    expect(callback).toHaveBeenCalledTimes(1)
    expect(callback).toHaveBeenCalledWith({ mode: 'all', canChoose: true })
  })

  it('getCardSharing returns the choice main holds, or null when the answer is wrong or the call fails', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(CARD_SHARING_GET_CHANNEL, { mode: 'none', canChoose: false })
    expect(await createBridge(ipc).getCardSharing()).toEqual({ mode: 'none', canChoose: false })

    ipc.answers.set(CARD_SHARING_GET_CHANNEL, null)
    expect(await createBridge(ipc).getCardSharing()).toBeNull()

    ipc.answers.set(CARD_SHARING_GET_CHANNEL, { mode: 'some', canChoose: true })
    expect(await createBridge(ipc).getCardSharing()).toBeNull()

    ipc.answers.set(CARD_SHARING_GET_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).getCardSharing()).toBeNull()
  })

  it('setCardSharing sends only one of the three choices, and reports what main answered', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(CARD_SHARING_SET_CHANNEL, true)

    expect(await createBridge(ipc).setCardSharing('all')).toBe(true)
    expect(ipc.invoked).toEqual([{ channel: CARD_SHARING_SET_CHANNEL, args: ['all'] }])

    ipc.invoked.length = 0
    expect(await createBridge(ipc).setCardSharing('everyone' as CardSharing)).toBe(false)
    expect(ipc.invoked).toEqual([])
  })

  it('setCardSharing says false, and never rejects, when main refuses or the call fails', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(CARD_SHARING_SET_CHANNEL, false)
    expect(await createBridge(ipc).setCardSharing('none')).toBe(false)

    ipc.answers.set(CARD_SHARING_SET_CHANNEL, 'maybe')
    expect(await createBridge(ipc).setCardSharing('none')).toBe(false)

    ipc.answers.set(CARD_SHARING_SET_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).setCardSharing('none')).toBe(false)
  })

  it('getDisplay returns the display main describes, or null when the answer is wrong or the call fails', async () => {
    const ipc = new FakeIpc()
    const display = { key: '1920x1080@1', width: 1920, height: 1080 }
    ipc.answers.set(DISPLAY_GET_CHANNEL, display)
    expect(await createBridge(ipc).getDisplay()).toEqual(display)

    ipc.answers.set(DISPLAY_GET_CHANNEL, { key: '', width: 0 })
    expect(await createBridge(ipc).getDisplay()).toBeNull()

    ipc.answers.set(DISPLAY_GET_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).getDisplay()).toBeNull()
  })

  it('passes valid display info on and drops anything else', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onDisplay(callback)

    ipc.emit(DISPLAY_CHANNEL, { key: '1920x1080@1', width: 1920, height: 1080 })
    ipc.emit(DISPLAY_CHANNEL, { key: '', width: 1920, height: 1080 })
    ipc.emit(DISPLAY_CHANNEL, { key: 'k', width: -1, height: 1080 })
    ipc.emit(DISPLAY_CHANNEL, 'text')

    expect(callback).toHaveBeenCalledTimes(1)
    expect(callback).toHaveBeenCalledWith({ key: '1920x1080@1', width: 1920, height: 1080 })
  })

  it('passes the reset command on and drops any other command', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onCommand(callback)

    ipc.emit(COMMAND_CHANNEL, 'reset-layout')
    ipc.emit(COMMAND_CHANNEL, 'delete-everything')

    expect(callback).toHaveBeenCalledTimes(1)
    expect(callback).toHaveBeenCalledWith('reset-layout')
  })

  it('getLayout asks for the layouts and returns them when valid', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(LAYOUT_GET_CHANNEL, LAYOUT)

    expect(await createBridge(ipc).getLayout()).toEqual(LAYOUT)
    expect(ipc.invoked).toEqual([{ channel: LAYOUT_GET_CHANNEL, args: [] }])
  })

  it('getLayout gives an empty layout, and never rejects, when the answer is wrong or the call fails', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(LAYOUT_GET_CHANNEL, { v: 7 })
    expect(await createBridge(ipc).getLayout()).toEqual(EMPTY_LAYOUT_FILE)

    ipc.answers.set(LAYOUT_GET_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).getLayout()).toEqual(EMPTY_LAYOUT_FILE)
  })

  it('saveLayout sends only a valid layout, and reports what main answered', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(LAYOUT_SAVE_CHANNEL, true)

    expect(await createBridge(ipc).saveLayout(LAYOUT)).toBe(true)
    expect(ipc.invoked).toEqual([{ channel: LAYOUT_SAVE_CHANNEL, args: [LAYOUT] }])

    ipc.invoked.length = 0
    expect(await createBridge(ipc).saveLayout({ v: 1 } as unknown as LayoutFile)).toBe(false)
    expect(ipc.invoked).toEqual([])
  })

  it('saveLayout says false, and never rejects, when main refuses or the call fails', async () => {
    const ipc = new FakeIpc()
    ipc.answers.set(LAYOUT_SAVE_CHANNEL, 'maybe')
    expect(await createBridge(ipc).saveLayout(LAYOUT)).toBe(false)

    ipc.answers.set(LAYOUT_SAVE_CHANNEL, new Error('main is gone'))
    expect(await createBridge(ipc).saveLayout(LAYOUT)).toBe(false)
  })

  it('passes a valid mode on and drops an invalid one', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onMode(callback)

    ipc.emit(OVERLAY_MODE_CHANNEL, 'edit')
    ipc.emit(OVERLAY_MODE_CHANNEL, 'bogus')

    expect(callback).toHaveBeenCalledTimes(1)
    expect(callback).toHaveBeenCalledWith('edit')
  })

  it('passes a valid state on and drops one with the wrong shape', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onState(callback)

    ipc.emit(STATE_CHANNEL, stateMessage)
    ipc.emit(STATE_CHANNEL, { v: 1, type: 'state' })
    ipc.emit(STATE_CHANNEL, 'text')

    expect(callback).toHaveBeenCalledTimes(1)
  })

  it('passes a valid catalogue on and drops one with the wrong shape', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onCatalogue(callback)

    ipc.emit(CATALOGUE_CHANNEL, catalogueMessage)
    ipc.emit(CATALOGUE_CHANNEL, { v: 1, type: 'catalogue', classes: [{ classId: 'x' }] })
    ipc.emit(CATALOGUE_CHANNEL, 'text')

    expect(callback).toHaveBeenCalledTimes(1)
  })

  it('passes a valid status on and drops one with the wrong shape', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onStatus(callback)

    ipc.emit(STATUS_CHANNEL, INITIAL_APP_STATUS)
    ipc.emit(STATUS_CHANNEL, { run: { state: 'exploded' } })

    expect(callback).toHaveBeenCalledTimes(1)
    expect(callback).toHaveBeenCalledWith(INITIAL_APP_STATUS)
  })

  it('passes a valid ask view on, whichever stage it is at, and drops one with the wrong shape', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onAsk(callback)

    ipc.emit(ASK_CHANNEL, { phase: 'asking', id: 3 })
    ipc.emit(ASK_CHANNEL, { phase: 'answered', message: adviceMessage })
    ipc.emit(ASK_CHANNEL, { phase: 'failed', reason: 'The host stopped.' })
    ipc.emit(ASK_CHANNEL, { phase: 'answered', message: { v: 1, type: 'advice' } })
    ipc.emit(ASK_CHANNEL, { phase: 'asking' })
    ipc.emit(ASK_CHANNEL, { phase: 'thinking' })
    ipc.emit(ASK_CHANNEL, 'text')

    expect(callback).toHaveBeenCalledTimes(3)
    expect(callback).toHaveBeenNthCalledWith(1, { phase: 'asking', id: 3 })
    expect(callback).toHaveBeenNthCalledWith(3, { phase: 'failed', reason: 'The host stopped.' })
  })

  it('stops listening when the returned function is called', () => {
    const ipc = new FakeIpc()
    const stop = createBridge(ipc).onState(vi.fn())
    expect(ipc.count(STATE_CHANNEL)).toBe(1)

    stop()

    expect(ipc.count(STATE_CHANNEL)).toBe(0)
  })

  it('does not hand the event object to the page', () => {
    const ipc = new FakeIpc()
    const callback = vi.fn()
    createBridge(ipc).onStatus(callback)

    ipc.emit(STATUS_CHANNEL, INITIAL_APP_STATUS)

    expect(callback.mock.calls[0]).toHaveLength(1)
  })
})
