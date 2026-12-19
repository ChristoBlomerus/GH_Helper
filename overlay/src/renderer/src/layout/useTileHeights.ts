import { useCallback, useEffect, useRef, useState } from 'react'
import type { TileId } from '../../../shared/layout'
import { SNAP } from './layout'

/** The tiles flow again at most this often, so that nothing jumps at every new line. */
export const FLOW_INTERVAL_MS = 1000

export type TileHeights = Readonly<Partial<Record<TileId, number>>>

export interface TileHeightsController {
  /** The heights the tiles were last laid out with. */
  heights: TileHeights
  /** A tile's content measured at this height (its whole height, title bar's room included). */
  report(id: TileId, height: number): void
  /**
   * True while a tile is being dragged or resized: the tiles do not flow again then, since a tile that moves under the mouse jumps.
   * What was waiting is taken the moment it is false again.
   */
  hold(held: boolean): void
}

/**
 * Collects the heights the tiles report and hands them on to the layout (docs/phase-4-plan.md §4b decision 3). A height counts when it
 * differs from the one in use by a step of the grid or more, and the layout takes new heights at most once a second. A tile that has no
 * height yet gets one at once, together with the others reporting in the same moment, so that the first picture is not wrong for a second.
 */
export function useTileHeights(intervalMs: number = FLOW_INTERVAL_MS): TileHeightsController {
  const [heights, setHeights] = useState<TileHeights>({})
  const reported = useRef<Partial<Record<TileId, number>>>({})
  const applied = useRef<Partial<Record<TileId, number>>>({})
  const lastFlow = useRef(Number.NEGATIVE_INFINITY)
  const timer = useRef<{ handle: ReturnType<typeof setTimeout>; dueAt: number } | null>(null)
  const held = useRef(false)
  const waiting = useRef(false)

  const flush = useCallback((): void => {
    timer.current = null
    if (held.current) {
      waiting.current = true
      return
    }
    waiting.current = false
    lastFlow.current = Date.now()
    applied.current = { ...reported.current }
    setHeights(applied.current)
  }, [])

  const hold = useCallback(
    (value: boolean): void => {
      held.current = value
      if (!value && waiting.current) flush()
    },
    [flush]
  )

  const report = useCallback(
    (id: TileId, height: number): void => {
      const next = Math.ceil(height / SNAP) * SNAP
      reported.current = { ...reported.current, [id]: next }
      const known = applied.current[id]
      if (known !== undefined && Math.abs(known - next) < SNAP) return
      const now = Date.now()
      const dueAt = known === undefined ? now : Math.max(now, lastFlow.current + intervalMs)
      if (timer.current !== null && timer.current.dueAt <= dueAt) return
      if (timer.current !== null) clearTimeout(timer.current.handle)
      timer.current = { handle: setTimeout(flush, dueAt - now), dueAt }
    },
    [flush, intervalMs]
  )

  useEffect(
    () => () => {
      if (timer.current !== null) clearTimeout(timer.current.handle)
    },
    []
  )

  return { heights, report, hold }
}
