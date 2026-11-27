import { act, fireEvent, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'
import { recoverLostPresses } from '../input/lostPress'
import { COUNTER_REFRESH_MS, useInputCounters } from './useInputCounters'

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

function advance(): void {
  act(() => {
    vi.advanceTimersByTime(COUNTER_REFRESH_MS)
  })
}

test('starts with every counter at zero', () => {
  const { result } = renderHook(() => useInputCounters())

  expect(result.current).toEqual({ down: 0, move: 0, up: 0, cancel: 0, recovered: 0 })
})

test('counts pointer events anywhere in the window and shows them at the next refresh', () => {
  const { result } = renderHook(() => useInputCounters())

  fireEvent.pointerDown(document.body)
  fireEvent.pointerMove(document.body)
  fireEvent.pointerMove(document.body)
  fireEvent.pointerUp(document.body)
  fireEvent.pointerCancel(document.body)
  expect(result.current).toEqual({ down: 0, move: 0, up: 0, cancel: 0, recovered: 0 }) // not re-rendered per event: moves arrive 100+ times a second
  advance()

  expect(result.current).toEqual({ down: 1, move: 2, up: 1, cancel: 1, recovered: 0 })
})

test('counts a press or click it had to supply as recovered, never as one the window received', () => {
  const stop = recoverLostPresses(window)
  const { result } = renderHook(() => useInputCounters())

  // Windows threw the button-down away: a move with the button held, then the button-up.
  document.body.dispatchEvent(
    new PointerEvent('pointermove', { bubbles: true, pointerType: 'mouse', button: -1, buttons: 1 })
  )
  document.body.dispatchEvent(
    new PointerEvent('pointerup', { bubbles: true, pointerType: 'mouse', button: 0, buttons: 0 })
  )
  advance()
  stop()

  expect(result.current).toEqual({ down: 0, move: 1, up: 1, cancel: 0, recovered: 2 })
})

test('stops listening and stops its timer when removed', () => {
  const remove = vi.spyOn(window, 'removeEventListener')
  const { unmount } = renderHook(() => useInputCounters())

  unmount()

  expect(remove.mock.calls.map(([type]) => type).sort()).toEqual([
    'ghcoach:recovered-press',
    'pointercancel',
    'pointerdown',
    'pointermove',
    'pointerup'
  ])
  expect(vi.getTimerCount()).toBe(0)
})
