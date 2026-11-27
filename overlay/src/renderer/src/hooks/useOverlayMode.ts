import { useEffect, useState } from 'react'
import type { OverlayMode } from '../../../shared/overlayMode'

/** The overlay mode the main process last pushed. Plain `view` when there is no preload bridge (a browser, a test). */
export function useOverlayMode(): OverlayMode {
  const [mode, setMode] = useState<OverlayMode>('view')
  useEffect(() => window.ghcoach?.onMode(setMode), [])
  return mode
}
