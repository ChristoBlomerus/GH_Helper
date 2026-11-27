import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import type { AppStatus } from '../../../shared/appStatus'
import { QUIET_AFTER_MS, useJournalQuiet } from './useJournalQuiet'

function status(lines: number, overrides: Partial<AppStatus> = {}): AppStatus {
  return {
    run: { state: 'running' },
    hostMode: 'live',
    status: {
      v: 1,
      type: 'status',
      journal: { file: 'journal-1.ndjson', lines, badLines: 0, lagMs: 100 },
      rules: { state: 'loaded', issues: 0 },
      error: null
    },
    ...overrides
  }
}

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
})

describe('useJournalQuiet', () => {
  it('is false while the journal keeps growing', () => {
    const hook = renderHook(({ s }) => useJournalQuiet(s), { initialProps: { s: status(10) } })

    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS - 1)
    })
    hook.rerender({ s: status(11) })
    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS - 1)
    })

    expect(hook.result.current).toBe(false)
  })

  it('turns true once the line count has not changed for a minute, and false again when it moves', () => {
    const hook = renderHook(({ s }) => useJournalQuiet(s), { initialProps: { s: status(10) } })

    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS)
    })
    expect(hook.result.current).toBe(true)

    hook.rerender({ s: status(11) })
    expect(hook.result.current).toBe(false)
  })

  it('is not restarted by a status that repeats the same count', () => {
    const hook = renderHook(({ s }) => useJournalQuiet(s), { initialProps: { s: status(10) } })

    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS - 1000)
    })
    hook.rerender({ s: status(10) })
    act(() => {
      vi.advanceTimersByTime(1000)
    })

    expect(hook.result.current).toBe(true)
  })

  it('starts over for a different journal file', () => {
    const hook = renderHook(({ s }) => useJournalQuiet(s), { initialProps: { s: status(10) } })
    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS)
    })
    expect(hook.result.current).toBe(true)

    const other = status(10)
    if (other.status?.journal) other.status.journal.file = 'journal-2.ndjson'
    hook.rerender({ s: other })

    expect(hook.result.current).toBe(false)
  })

  it('waits a minute again when the host comes back to the same journal position', () => {
    const hook = renderHook(({ s }) => useJournalQuiet(s), { initialProps: { s: status(10) } })
    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS)
    })
    expect(hook.result.current).toBe(true)

    hook.rerender({
      s: status(10, { run: { state: 'restarting', inMs: 500, attempt: 1, lastExit: 'x' } })
    })
    expect(hook.result.current).toBe(false)
    hook.rerender({ s: status(10) })

    expect(hook.result.current).toBe(false)
    act(() => {
      vi.advanceTimersByTime(QUIET_AFTER_MS)
    })
    expect(hook.result.current).toBe(true)
  })

  it('is never true in a replay (its journal ends by design), without a journal, or when the host is not running', () => {
    const cases: (AppStatus | null)[] = [
      status(10, { hostMode: 'replay' }),
      { run: { state: 'running' }, hostMode: 'live', status: null },
      status(10, { run: { state: 'restarting', inMs: 1000, attempt: 1, lastExit: 'x' } }),
      null
    ]
    for (const given of cases) {
      const hook = renderHook(() => useJournalQuiet(given))
      act(() => {
        vi.advanceTimersByTime(QUIET_AFTER_MS * 2)
      })
      expect(hook.result.current).toBe(false)
    }
  })

  it('clears its timer when it is unmounted', () => {
    const hook = renderHook(() => useJournalQuiet(status(10)))

    hook.unmount()

    expect(vi.getTimerCount()).toBe(0)
  })
})
