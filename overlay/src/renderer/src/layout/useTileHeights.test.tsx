import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FLOW_INTERVAL_MS, useTileHeights } from './useTileHeights'

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
})

describe('useTileHeights', () => {
  it('takes the first heights of all the tiles that report in the same moment together, at once, on the grid', () => {
    const { result } = renderHook(() => useTileHeights())

    act(() => {
      result.current.report('damage', 301)
      result.current.report('pace', 256)
    })
    expect(result.current.heights).toEqual({})

    act(() => {
      vi.advanceTimersByTime(0)
    })
    expect(result.current.heights).toEqual({ damage: 304, pace: 256 })
  })

  it('ignores a change smaller than a step of the grid', () => {
    const { result } = renderHook(() => useTileHeights())
    act(() => {
      result.current.report('damage', 304)
      vi.advanceTimersByTime(0)
    })
    const before = result.current.heights

    act(() => {
      result.current.report('damage', 303)
      vi.advanceTimersByTime(FLOW_INTERVAL_MS * 2)
    })

    expect(result.current.heights).toBe(before)
  })

  it('takes later changes only once the last flow was a second ago, and all of them in one flow', () => {
    const { result } = renderHook(() => useTileHeights())
    act(() => {
      result.current.report('damage', 304)
      result.current.report('pace', 256)
      vi.advanceTimersByTime(0)
    })

    act(() => {
      vi.advanceTimersByTime(100)
      result.current.report('damage', 400)
      result.current.report('pace', 320)
      vi.advanceTimersByTime(FLOW_INTERVAL_MS - 200)
    })
    expect(result.current.heights).toEqual({ damage: 304, pace: 256 })

    act(() => {
      vi.advanceTimersByTime(200)
    })
    expect(result.current.heights).toEqual({ damage: 400, pace: 320 })
  })

  it('gives a tile with no height yet one at once even inside the window', () => {
    const { result } = renderHook(() => useTileHeights())
    act(() => {
      result.current.report('damage', 304)
      vi.advanceTimersByTime(0)
    })

    act(() => {
      vi.advanceTimersByTime(100)
      result.current.report('threat', 288)
      vi.advanceTimersByTime(0)
    })

    expect(result.current.heights).toEqual({ damage: 304, threat: 288 })
  })

  it('does not flow while a tile is being dragged, and takes what waited the moment it is let go', () => {
    const { result } = renderHook(() => useTileHeights())
    act(() => {
      result.current.report('damage', 304)
      vi.advanceTimersByTime(0)
    })

    act(() => {
      result.current.hold(true)
      result.current.report('damage', 400)
      vi.advanceTimersByTime(FLOW_INTERVAL_MS * 3)
    })
    expect(result.current.heights).toEqual({ damage: 304 })

    act(() => {
      result.current.hold(false)
    })
    expect(result.current.heights).toEqual({ damage: 400 })
  })

  it('does not set state after it is gone', () => {
    const { result, unmount } = renderHook(() => useTileHeights())
    act(() => {
      result.current.report('damage', 304)
    })

    unmount()

    expect(() => vi.advanceTimersByTime(FLOW_INTERVAL_MS * 2)).not.toThrow()
  })
})
