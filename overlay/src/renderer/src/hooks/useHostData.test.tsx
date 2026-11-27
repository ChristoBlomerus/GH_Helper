import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { INITIAL_APP_STATUS } from '../../../shared/appStatus'
import { fixtureState } from '../../../shared/protocolFixtures'
import { installFakeBridge, removeFakeBridge, type FakeBridge } from '../test/fakeBridge'
import { useAppStatus, useHostState } from './useHostData'

let bridge: FakeBridge

beforeEach(() => {
  bridge = installFakeBridge()
})

afterEach(removeFakeBridge)

test('has no state until the main process pushes one, then follows the latest', () => {
  const { result } = renderHook(() => useHostState())
  expect(result.current).toBeNull()

  const first = fixtureState()
  act(() => bridge.pushState(first))
  expect(result.current).toBe(first)

  const second = { ...first, seq: first.seq + 1 }
  act(() => bridge.pushState(second))
  expect(result.current).toBe(second)
})

test('has no status until the main process pushes one, then follows the latest', () => {
  const { result } = renderHook(() => useAppStatus())
  expect(result.current).toBeNull()

  act(() => bridge.pushStatus(INITIAL_APP_STATUS))

  expect(result.current).toBe(INITIAL_APP_STATUS)
})

test('stops listening when the component unmounts', () => {
  const state = renderHook(() => useHostState())
  const status = renderHook(() => useAppStatus())
  expect(bridge.listenerCount('state')).toBe(1)
  expect(bridge.listenerCount('status')).toBe(1)

  state.unmount()
  expect(bridge.listenerCount('state')).toBe(0)
  expect(bridge.listenerCount('status')).toBe(1)
  status.unmount()
  expect(bridge.listenerCount('status')).toBe(0)
})

test('stays empty when the preload bridge is missing (a plain browser)', () => {
  removeFakeBridge()

  const state = renderHook(() => useHostState())
  const status = renderHook(() => useAppStatus())

  expect(state.result.current).toBeNull()
  expect(status.result.current).toBeNull()
})
