import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { LayoutFile, TileRect } from '../../../shared/layout'
import {
  TEST_DISPLAY,
  installFakeBridge,
  removeFakeBridge,
  type FakeBridge,
  type FakeBridgeOptions
} from '../test/fakeBridge'
import { defaultLayout, hideTile, setTileRect } from './layout'
import { UNDO_WINDOW_MS, useLayout } from './useLayout'

let bridge: FakeBridge

function mount(
  options: FakeBridgeOptions = {}
): ReturnType<typeof renderHook<ReturnType<typeof useLayout>, unknown>> {
  bridge = installFakeBridge(options)
  return renderHook(() => useLayout())
}

async function ready(hook: ReturnType<typeof mount>): Promise<void> {
  await act(async () => {
    await Promise.resolve()
    await Promise.resolve()
  })
  expect(hook.result.current.layout).not.toBeNull()
}

function tile(hook: ReturnType<typeof mount>, id: string): TileRect {
  const found = hook.result.current.layout?.tiles.find((candidate) => candidate.id === id)
  if (found === undefined) throw new Error(`no tile ${id}`)
  return found
}

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
  removeFakeBridge()
})

describe('loading', () => {
  it('has no layout until the display and the saved layouts have arrived, then the default layout', async () => {
    const hook = mount()
    expect(hook.result.current.layout).toBeNull()
    expect(hook.result.current.ready).toBe(false)

    await ready(hook)

    expect(hook.result.current.ready).toBe(true)
    expect(hook.result.current.layout).toEqual(defaultLayout(TEST_DISPLAY))
    expect(hook.result.current.display).toEqual({ width: 1920, height: 1080 })
  })

  it('uses the layout saved for this display', async () => {
    const saved = hideTile(
      setTileRect(
        defaultLayout(TEST_DISPLAY),
        'pace',
        { x: 400, y: 400, w: 360, h: 200 },
        TEST_DISPLAY
      ),
      'deck'
    )
    const layout: LayoutFile = { v: 1, displays: { [TEST_DISPLAY.key]: saved } }

    const hook = mount({ layout })
    await ready(hook)

    expect(hook.result.current.layout).toEqual(saved)
  })

  it('ignores a layout saved for another display', async () => {
    const other = hideTile(defaultLayout(TEST_DISPLAY), 'deck')
    const hook = mount({ layout: { v: 1, displays: { 'some-other-display': other } } })
    await ready(hook)

    expect(hook.result.current.layout).toEqual(defaultLayout(TEST_DISPLAY))
  })

  it('works in memory, laid out for the window, when there is no preload bridge', async () => {
    removeFakeBridge()
    const hook = renderHook(() => useLayout())
    await act(async () => {
      await Promise.resolve()
    })

    expect(hook.result.current.layout).toEqual(
      defaultLayout({ width: window.innerWidth, height: window.innerHeight })
    )
    act(() => hook.result.current.hideTile('deck'))
    expect(hook.result.current.layout?.hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team',
      'deck'
    ])
  })

  it('uses the window size when main cannot say which display it is', async () => {
    const hook = mount({ display: null })
    await ready(hook)

    expect(hook.result.current.display).toEqual({
      width: window.innerWidth,
      height: window.innerHeight
    })
  })

  it('stops listening when it is unmounted', async () => {
    const hook = mount()
    await ready(hook)
    expect(bridge.listenerCount('display')).toBe(1)
    expect(bridge.listenerCount('command')).toBe(1)

    hook.unmount()

    expect(bridge.listenerCount('display')).toBe(0)
    expect(bridge.listenerCount('command')).toBe(0)
  })
})

describe('before the saved layouts have arrived', () => {
  it('ignores a reset from the tray, so it cannot send main a layout that holds only this display', async () => {
    const hook = mount()
    act(() => bridge.pushDisplay(TEST_DISPLAY))

    act(() => bridge.pushCommand('reset-layout'))
    await ready(hook)

    expect(bridge.saved).toHaveLength(0)
    expect(hook.result.current.canUndoReset).toBe(false)
  })

  it('ignores changes too', async () => {
    const hook = mount()
    act(() => bridge.pushDisplay(TEST_DISPLAY))

    act(() => hook.result.current.hideTile('deck'))
    await ready(hook)

    expect(bridge.saved).toHaveLength(0)
    expect(hook.result.current.layout?.hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team'
    ])
  })
})

describe('changes', () => {
  it('moves a tile and saves the layouts under this display', async () => {
    const hook = mount()
    await ready(hook)

    act(() =>
      hook.result.current.moveTile(
        'damage',
        { x: 400, y: 200, w: 400, h: 240 },
        { placed: 'user', fit: 'fixed' }
      )
    )

    const moved = { id: 'damage', x: 400, y: 200, w: 400, h: 240, fit: 'fixed', placed: 'user' }
    expect(tile(hook, 'damage')).toEqual(moved)
    expect(bridge.saved).toHaveLength(1)
    expect(bridge.saved[0].displays[TEST_DISPLAY.key].tiles.find((t) => t.id === 'damage')).toEqual(
      moved
    )
  })

  it('gives a tile back its default width and its content-following height with Fit', async () => {
    const hook = mount()
    await ready(hook)
    act(() =>
      hook.result.current.moveTile(
        'damage',
        { x: 400, y: 200, w: 520, h: 640 },
        { placed: 'user', fit: 'fixed' }
      )
    )

    act(() => hook.result.current.fitTile('damage'))

    const defaultWidth = defaultLayout(TEST_DISPLAY).tiles.find((t) => t.id === 'damage')?.w
    expect(defaultWidth).toBeDefined()
    expect(tile(hook, 'damage')).toMatchObject({ w: defaultWidth, fit: 'content', placed: 'auto' })
    expect(bridge.saved).toHaveLength(2)
  })

  it('hides a tile and shows it again where it was', async () => {
    const hook = mount()
    await ready(hook)
    const before = tile(hook, 'support')

    act(() => hook.result.current.hideTile('support'))
    expect(hook.result.current.layout?.hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team',
      'support'
    ])
    act(() => hook.result.current.showTile('support'))

    expect(hook.result.current.layout?.hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team'
    ])
    expect(tile(hook, 'support')).toEqual(before)
    expect(bridge.saved).toHaveLength(2)
  })

  it('keeps each display its own layout when the display changes and changes back', async () => {
    const hook = mount()
    await ready(hook)
    act(() => hook.result.current.hideTile('deck'))

    act(() => bridge.pushDisplay({ key: '2560x1440@1', width: 2560, height: 1440 }))
    expect(hook.result.current.layout).toEqual(defaultLayout({ width: 2560, height: 1440 }))
    expect(hook.result.current.display).toEqual({ width: 2560, height: 1440 })

    act(() => bridge.pushDisplay(TEST_DISPLAY))
    expect(hook.result.current.layout?.hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team',
      'deck'
    ])
  })
})

describe('reset and undo', () => {
  async function changed(): Promise<ReturnType<typeof mount>> {
    const hook = mount()
    await ready(hook)
    act(() => hook.result.current.moveTile('board', { x: 800, y: 400, w: 336, h: 128 }))
    act(() => hook.result.current.hideTile('deck'))
    return hook
  }

  it('puts the default layout back, and offers an undo', async () => {
    const hook = await changed()

    act(() => hook.result.current.reset())

    expect(hook.result.current.layout).toEqual(defaultLayout(TEST_DISPLAY))
    expect(hook.result.current.canUndoReset).toBe(true)
    expect(bridge.saved[bridge.saved.length - 1].displays[TEST_DISPLAY.key]).toEqual(
      defaultLayout(TEST_DISPLAY)
    )
  })

  it('undo brings back the layout from before the reset, in one step, and saves it', async () => {
    const hook = await changed()
    const before = hook.result.current.layout

    act(() => hook.result.current.reset())
    act(() => hook.result.current.undoReset())

    expect(hook.result.current.layout).toEqual(before)
    expect(hook.result.current.canUndoReset).toBe(false)
    expect(bridge.saved[bridge.saved.length - 1].displays[TEST_DISPLAY.key]).toEqual(before)
  })

  it('takes the undo away after ten seconds', async () => {
    const hook = await changed()
    act(() => hook.result.current.reset())

    act(() => {
      vi.advanceTimersByTime(UNDO_WINDOW_MS - 1)
    })
    expect(hook.result.current.canUndoReset).toBe(true)
    act(() => {
      vi.advanceTimersByTime(1)
    })

    expect(hook.result.current.canUndoReset).toBe(false)
  })

  it('takes the undo away when something else is changed, so it cannot undo later work', async () => {
    const hook = await changed()
    act(() => hook.result.current.reset())

    act(() => hook.result.current.hideTile('support'))

    expect(hook.result.current.canUndoReset).toBe(false)
  })

  it('resets when the tray asks, with an undo', async () => {
    const hook = await changed()

    act(() => bridge.pushCommand('reset-layout'))

    expect(hook.result.current.layout).toEqual(defaultLayout(TEST_DISPLAY))
    expect(hook.result.current.canUndoReset).toBe(true)
  })

  it('a second reset keeps the undo of the first, so it still brings back the original layout', async () => {
    const hook = await changed()
    const before = hook.result.current.layout

    act(() => hook.result.current.reset())
    act(() => hook.result.current.reset())
    act(() => hook.result.current.undoReset())

    expect(hook.result.current.layout).toEqual(before)
  })

  it('a reset of a layout that is already the default does nothing: no save, no undo to offer', async () => {
    const hook = mount()
    await ready(hook)

    act(() => hook.result.current.reset())

    expect(hook.result.current.canUndoReset).toBe(false)
    expect(bridge.saved).toHaveLength(0)
  })

  it('keeps the undo when the same display is announced again, and drops it for another display', async () => {
    const hook = await changed()
    act(() => hook.result.current.reset())

    act(() => bridge.pushDisplay(TEST_DISPLAY))
    expect(hook.result.current.canUndoReset).toBe(true)

    act(() => bridge.pushDisplay({ key: '2560x1440@1', width: 2560, height: 1440 }))
    expect(hook.result.current.canUndoReset).toBe(false)
  })

  it('does nothing on undo when there is nothing to undo', async () => {
    const hook = await changed()
    const before = hook.result.current.layout

    act(() => hook.result.current.undoReset())

    expect(hook.result.current.layout).toEqual(before)
  })
})
