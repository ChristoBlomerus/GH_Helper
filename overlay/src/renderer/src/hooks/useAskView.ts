import { useEffect, useState } from 'react'
import { IDLE_ASK, type AskView } from '../../../shared/ask'

/**
 * Where the "What should I do next?" question has got to. It lives with the app and not with the tile, so the answer is still there
 * when the tile is left and shown again (the toolbar's full view replaces Home); nothing until the main process pushes a view, and
 * always idle without a preload bridge (a plain browser).
 */
export function useAskView(): AskView {
  const [view, setView] = useState<AskView>(IDLE_ASK)
  useEffect(() => window.ghcoach?.onAsk(setView), [])
  return view
}
