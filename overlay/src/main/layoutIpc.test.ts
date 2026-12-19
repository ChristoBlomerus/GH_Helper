// @vitest-environment node
import { describe, expect, test, vi, type Mock } from 'vitest'
import {
  CATALOGUE_GET_CHANNEL,
  DISPLAY_GET_CHANNEL,
  LAYOUT_GET_CHANNEL,
  LAYOUT_SAVE_CHANNEL
} from '../shared/channels'
import { EMPTY_LAYOUT_FILE, type DisplayInfo, type LayoutFile } from '../shared/layout'
import type { CatalogueMessage } from '../shared/protocol'
import { registerLayoutIpc, type IpcHandler } from './layoutIpc'

const DISPLAY: DisplayInfo = { key: '1920x1080@1', width: 1920, height: 1080 }
const CATALOGUE: CatalogueMessage = { v: 1, type: 'catalogue', classes: [] }
const OVERLAY = { name: 'the overlay page' }
const STRANGER = { name: 'some other page' }
const SAVED: LayoutFile = {
  v: 1,
  displays: { [DISPLAY.key]: { tiles: [{ id: 'damage', x: 8, y: 8, w: 360, h: 216 }], hidden: [] } }
}

interface Setup {
  call(channel: string, sender: unknown, ...args: unknown[]): unknown
  store: { current: LayoutFile; accept: Mock<(value: unknown) => boolean> }
  handlers: Map<string, IpcHandler>
}

function setup(current: LayoutFile = SAVED, held: CatalogueMessage | null = CATALOGUE): Setup {
  const handlers = new Map<string, IpcHandler>()
  const store = { current, accept: vi.fn((value: unknown) => value !== 'bad') }
  registerLayoutIpc(
    { handle: (channel, handler) => handlers.set(channel, handler) },
    { owns: (sender) => sender === OVERLAY, display: () => DISPLAY, catalogue: () => held, store }
  )
  const call = (channel: string, sender: unknown, ...args: unknown[]): unknown => {
    const handler = handlers.get(channel)
    if (handler === undefined) throw new Error(`nothing handles ${channel}`)
    return handler({ sender }, ...args)
  }
  return { call, store, handlers }
}

describe('registerLayoutIpc', () => {
  test('handles exactly the display, catalogue and layout channels', () => {
    const { handlers } = setup()

    expect([...handlers.keys()].sort()).toEqual(
      [CATALOGUE_GET_CHANNEL, DISPLAY_GET_CHANNEL, LAYOUT_GET_CHANNEL, LAYOUT_SAVE_CHANNEL].sort()
    )
  })

  test('tells the overlay page which display it is on', () => {
    expect(setup().call(DISPLAY_GET_CHANNEL, OVERLAY)).toEqual(DISPLAY)
  })

  test('gives the overlay page the catalogue main holds, or nothing when the host sent none', () => {
    expect(setup().call(CATALOGUE_GET_CHANNEL, OVERLAY)).toBe(CATALOGUE)
    expect(setup(SAVED, null).call(CATALOGUE_GET_CHANNEL, OVERLAY)).toBeNull()
  })

  test('gives the overlay page the saved layouts', () => {
    expect(setup().call(LAYOUT_GET_CHANNEL, OVERLAY)).toBe(SAVED)
  })

  test('keeps a layout the overlay page sends, and says so', () => {
    const { call, store } = setup()

    expect(call(LAYOUT_SAVE_CHANNEL, OVERLAY, SAVED)).toBe(true)
    expect(store.accept).toHaveBeenCalledWith(SAVED)
  })

  test('says no to a layout the store refuses', () => {
    expect(setup().call(LAYOUT_SAVE_CHANNEL, OVERLAY, 'bad')).toBe(false)
  })

  test('answers any other sender with nothing, and saves nothing it sends', () => {
    const { call, store } = setup()

    expect(call(DISPLAY_GET_CHANNEL, STRANGER)).toBeNull()
    expect(call(CATALOGUE_GET_CHANNEL, STRANGER)).toBeNull()
    expect(call(LAYOUT_GET_CHANNEL, STRANGER)).toEqual(EMPTY_LAYOUT_FILE)
    expect(call(LAYOUT_SAVE_CHANNEL, STRANGER, SAVED)).toBe(false)
    expect(store.accept).not.toHaveBeenCalled()
  })

  test('ignores everything but the first argument of a save', () => {
    const { call, store } = setup()

    call(LAYOUT_SAVE_CHANNEL, OVERLAY, SAVED, 'extra', 42)

    expect(store.accept).toHaveBeenCalledWith(SAVED)
    expect(store.accept.mock.calls[0]).toHaveLength(1)
  })
})
