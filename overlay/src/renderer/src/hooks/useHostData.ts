import { useEffect, useState } from 'react'
import type { AppStatus } from '../../../shared/appStatus'
import type { StateMessage } from '../../../shared/protocol'

/** The host's latest tiles; null until the main process has pushed any (and always null without a preload bridge, e.g. in a browser). */
export function useHostState(): StateMessage | null {
  const [state, setState] = useState<StateMessage | null>(null)
  useEffect(() => window.ghcoach?.onState(setState), [])
  return state
}

/** The host process and journal status; null until the main process has pushed it. */
export function useAppStatus(): AppStatus | null {
  const [status, setStatus] = useState<AppStatus | null>(null)
  useEffect(() => window.ghcoach?.onStatus(setStatus), [])
  return status
}
