import { act, renderHook, waitFor } from '@testing-library/react'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { INITIAL_APP_STATUS } from '../../../shared/appStatus'
import { fixtureCatalogue, fixtureState } from '../../../shared/protocolFixtures'
import { installFakeBridge, removeFakeBridge, type FakeBridge } from '../test/fakeBridge'
import { useAppStatus, useCardSharing, useCatalogue, useHostState } from './useHostData'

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

test('has no catalogue until the main process pushes one, then follows the latest', () => {
  const { result } = renderHook(() => useCatalogue())
  expect(result.current).toBeNull()

  const first = fixtureCatalogue()
  act(() => bridge.pushCatalogue(first))
  expect(result.current).toBe(first)

  const second = { ...first, classes: [] }
  act(() => bridge.pushCatalogue(second))
  expect(result.current).toBe(second)
})

test('picks up the catalogue main already holds when the page starts listening late', async () => {
  const held = fixtureCatalogue()
  removeFakeBridge()
  bridge = installFakeBridge({ catalogue: held })

  const { result } = renderHook(() => useCatalogue())
  expect(result.current).toBeNull()

  await waitFor(() => expect(result.current).toBe(held))
})

test('a catalogue pushed before the answer arrives is not overwritten by the older one main held', async () => {
  const held = fixtureCatalogue()
  const pushed = { ...held, classes: [] }
  removeFakeBridge()
  bridge = installFakeBridge({ catalogue: held })

  const { result } = renderHook(() => useCatalogue())
  act(() => bridge.pushCatalogue(pushed))
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0))
  })

  expect(result.current).toBe(pushed)
})

test('has no card sharing choice until main says, then follows the latest', () => {
  const { result } = renderHook(() => useCardSharing())
  expect(result.current).toBeNull()

  const first = { mode: 'yours', canChoose: false } as const
  act(() => bridge.pushCardSharing(first))
  expect(result.current).toBe(first)

  const second = { mode: 'all', canChoose: true } as const
  act(() => bridge.pushCardSharing(second))
  expect(result.current).toBe(second)
})

test('picks up the card sharing choice main already holds when the page starts listening late', async () => {
  const held = { mode: 'none', canChoose: true } as const
  removeFakeBridge()
  bridge = installFakeBridge({ cardSharing: held })

  const { result } = renderHook(() => useCardSharing())
  expect(result.current).toBeNull()

  await waitFor(() => expect(result.current).toBe(held))
})

test('a card sharing choice pushed before the answer arrives is not overwritten by the older one main held', async () => {
  const held = { mode: 'yours', canChoose: true } as const
  const pushed = { mode: 'all', canChoose: true } as const
  removeFakeBridge()
  bridge = installFakeBridge({ cardSharing: held })

  const { result } = renderHook(() => useCardSharing())
  act(() => bridge.pushCardSharing(pushed))
  await act(async () => {
    await new Promise((resolve) => setTimeout(resolve, 0))
  })

  expect(result.current).toBe(pushed)
})

test('stops listening when the component unmounts', () => {
  const state = renderHook(() => useHostState())
  const status = renderHook(() => useAppStatus())
  const catalogue = renderHook(() => useCatalogue())
  const sharing = renderHook(() => useCardSharing())
  expect(bridge.listenerCount('state')).toBe(1)
  expect(bridge.listenerCount('status')).toBe(1)
  expect(bridge.listenerCount('catalogue')).toBe(1)
  expect(bridge.listenerCount('cardSharing')).toBe(1)

  state.unmount()
  expect(bridge.listenerCount('state')).toBe(0)
  expect(bridge.listenerCount('status')).toBe(1)
  status.unmount()
  expect(bridge.listenerCount('status')).toBe(0)
  catalogue.unmount()
  expect(bridge.listenerCount('catalogue')).toBe(0)
  sharing.unmount()
  expect(bridge.listenerCount('cardSharing')).toBe(0)
})

test('stays empty when the preload bridge is missing (a plain browser)', () => {
  removeFakeBridge()

  const state = renderHook(() => useHostState())
  const status = renderHook(() => useAppStatus())
  const catalogue = renderHook(() => useCatalogue())
  const sharing = renderHook(() => useCardSharing())

  expect(state.result.current).toBeNull()
  expect(status.result.current).toBeNull()
  expect(catalogue.result.current).toBeNull()
  expect(sharing.result.current).toBeNull()
})
