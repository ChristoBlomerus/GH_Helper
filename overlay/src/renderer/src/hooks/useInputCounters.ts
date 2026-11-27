import { useEffect, useState } from 'react'
import { RECOVERED_EVENT, isRecovered } from '../input/lostPress'

/** Pointer moves arrive 100+ times a second, so the numbers are published at the tiles' own 4 Hz rate. */
export const COUNTER_REFRESH_MS = 250

export interface InputCounters {
  down: number
  move: number
  up: number
  cancel: number
  /** Presses and clicks Windows threw away and the page supplied (input/lostPress.ts); never counted as `down`. */
  recovered: number
}

const ZERO: InputCounters = { down: 0, move: 0, up: 0, cancel: 0, recovered: 0 }
const EVENTS: Record<string, Exclude<keyof InputCounters, 'recovered'>> = {
  pointerdown: 'down',
  pointermove: 'move',
  pointerup: 'up',
  pointercancel: 'cancel'
}

/**
 * How many pointer events the window has received. A diagnostic for the overlay spike: on a machine where dragging fails
 * it shows whether the clicks reach the page at all (down), end (up) or are cancelled by the system (cancel).
 */
export function useInputCounters(): InputCounters {
  const [counters, setCounters] = useState<InputCounters>(ZERO)

  useEffect(() => {
    const live = { ...ZERO }
    const listeners = Object.entries(EVENTS).map(([type, key]) => {
      // Only what the window really received: a press the page supplied would hide the fault this diagnostic is for.
      const listener = (event: Event): void => {
        if (!isRecovered(event)) live[key]++
      }
      window.addEventListener(type, listener, true)
      return [type, listener] as const
    })
    const onRecovered = (): void => {
      live.recovered++
    }
    window.addEventListener(RECOVERED_EVENT, onRecovered)
    const timer = setInterval(() => {
      setCounters((shown) => (sameCounts(shown, live) ? shown : { ...live }))
    }, COUNTER_REFRESH_MS)

    return () => {
      clearInterval(timer)
      for (const [type, listener] of listeners) window.removeEventListener(type, listener, true)
      window.removeEventListener(RECOVERED_EVENT, onRecovered)
    }
  }, [])

  return counters
}

function sameCounts(a: InputCounters, b: InputCounters): boolean {
  return (
    a.down === b.down &&
    a.move === b.move &&
    a.up === b.up &&
    a.cancel === b.cancel &&
    a.recovered === b.recovered
  )
}
