import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { IDLE_ASK, type AskView } from '../../../shared/ask'
import { fixtureAdvice } from '../../../shared/protocolFixtures'
import { installFakeBridge, removeFakeBridge, type FakeBridge } from '../test/fakeBridge'
import { useAskView } from './useAskView'

let bridge: FakeBridge

beforeEach(() => {
  bridge = installFakeBridge()
})

afterEach(removeFakeBridge)

test('is idle until the main process pushes a view, then follows the latest', () => {
  const { result } = renderHook(() => useAskView())
  expect(result.current).toBe(IDLE_ASK)

  const asking: AskView = { phase: 'asking', id: 4 }
  act(() => bridge.pushAsk(asking))
  expect(result.current).toBe(asking)

  const answered: AskView = { phase: 'answered', message: fixtureAdvice() }
  act(() => bridge.pushAsk(answered))
  expect(result.current).toBe(answered)
})

test('stops listening when the component unmounts', () => {
  const hook = renderHook(() => useAskView())
  expect(bridge.listenerCount('ask')).toBe(1)

  hook.unmount()

  expect(bridge.listenerCount('ask')).toBe(0)
})

test('stays idle when the preload bridge is missing (a plain browser)', () => {
  removeFakeBridge()

  const { result } = renderHook(() => useAskView())

  expect(result.current).toBe(IDLE_ASK)
})
