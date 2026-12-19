import { useEffect, useState } from 'react'
import type { AppStatus } from '../../../shared/appStatus'
import type { CardSharingView } from '../../../shared/cardSharing'
import type { CatalogueMessage, StateMessage } from '../../../shared/protocol'

/** The host's latest tiles; null until the main process has pushed any (and always null without a preload bridge, e.g. in a browser). */
export function useHostState(): StateMessage | null {
  const [state, setState] = useState<StateMessage | null>(null)
  useEffect(() => window.ghcoach?.onState(setState), [])
  return state
}

/** The party classes' cards as the host drew them; null until the rules have loaded and the party is known (and always null without a preload bridge). */
export function useCatalogue(): CatalogueMessage | null {
  const [catalogue, setCatalogue] = useState<CatalogueMessage | null>(null)
  useEffect(() => {
    const bridge = window.ghcoach
    if (bridge === undefined) return undefined
    let live = true
    const stop = bridge.onCatalogue(setCatalogue)
    // The host sends the catalogue once, and the push made when the page loaded can come before this listener: ask for what main holds.
    // A newer push that landed meanwhile wins over the answer.
    void bridge.getCatalogue().then((held) => {
      if (live && held !== null) setCatalogue((current) => current ?? held)
    })
    return () => {
      live = false
      stop()
    }
  }, [])
  return catalogue
}

/**
 * Whose cards the plugin is told to list, and whether a choice can reach it yet (the toolbar's copy of the tray's choice); null until main
 * has said (and always null without a preload bridge).
 */
export function useCardSharing(): CardSharingView | null {
  const [view, setView] = useState<CardSharingView | null>(null)
  useEffect(() => {
    const bridge = window.ghcoach
    if (bridge === undefined) return undefined
    let live = true
    const stop = bridge.onCardSharing(setView)
    // The push made when the page loaded can come before this listener: ask for what main holds. A newer push that landed meanwhile wins.
    void bridge.getCardSharing().then((held) => {
      if (live && held !== null) setView((current) => current ?? held)
    })
    return () => {
      live = false
      stop()
    }
  }, [])
  return view
}

/** The host process and journal status; null until the main process has pushed it. */
export function useAppStatus(): AppStatus | null {
  const [status, setStatus] = useState<AppStatus | null>(null)
  useEffect(() => window.ghcoach?.onStatus(setStatus), [])
  return status
}
