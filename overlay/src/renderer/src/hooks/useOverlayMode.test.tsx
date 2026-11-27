import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { installFakeBridge, removeFakeBridge, type FakeBridge } from '../test/fakeBridge'
import { useOverlayMode } from './useOverlayMode'

let bridge: FakeBridge

beforeEach(() => {
  bridge = installFakeBridge()
})

afterEach(removeFakeBridge)

test('starts in view mode, the mode a freshly shown overlay has', () => {
  const { result } = renderHook(() => useOverlayMode())

  expect(result.current).toBe('view')
})

test('follows the modes the main process pushes', () => {
  const { result } = renderHook(() => useOverlayMode())

  act(() => bridge.pushMode('edit'))
  expect(result.current).toBe('edit')
  act(() => bridge.pushMode('hidden'))
  expect(result.current).toBe('hidden')
})

test('stops listening when the component unmounts', () => {
  const { unmount } = renderHook(() => useOverlayMode())
  expect(bridge.listenerCount('mode')).toBe(1)

  unmount()

  expect(bridge.listenerCount('mode')).toBe(0)
})

test('stays in view mode when the preload bridge is missing (a plain browser)', () => {
  removeFakeBridge()

  const { result } = renderHook(() => useOverlayMode())

  expect(result.current).toBe('view')
})
