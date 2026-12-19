import { useCallback, useEffect, useMemo, useRef, useState } from 'react'
import {
  EMPTY_LAYOUT_FILE,
  type DisplayInfo,
  type DisplayLayout,
  type LayoutFile,
  type TileId
} from '../../../shared/layout'
import {
  defaultLayout,
  fitTile as fitInLayout,
  hideTile as hideInLayout,
  normalizeLayout,
  setTileRect,
  showTile as showInLayout,
  withDisplay,
  type Rect,
  type Size,
  type TilePatch
} from './layout'

/** After a reset, the layout from before it can be brought back for this long. */
export const UNDO_WINDOW_MS = 10_000

export interface LayoutController {
  /** True once the display and the saved layouts have arrived. */
  ready: boolean
  /** The size tiles are laid out in (the display the overlay is on). */
  display: Size | null
  layout: DisplayLayout | null
  canUndoReset: boolean
  /** `patch` says what the user changed: a tile they moved stays where it is, one they gave a height keeps it. */
  moveTile(id: TileId, rect: Rect, patch?: TilePatch): void
  /** Gives a tile back its default width and a height that follows its content, and has it flow with the others again. */
  fitTile(id: TileId): void
  hideTile(id: TileId): void
  showTile(id: TileId): void
  reset(): void
  undoReset(): void
}

interface Undo {
  key: string
  layout: DisplayLayout
}

/** Without Electron (a browser, a test) there is no main process to ask, so the window itself is the display. */
function windowDisplay(): DisplayInfo {
  return { key: 'window', width: window.innerWidth, height: window.innerHeight }
}

/**
 * The layout of the tiles on the display the overlay is on: loads the saved layouts and the display, applies changes with the
 * pure functions in layout.ts, and sends every change to main to be saved. Each display keeps its own layout.
 * `onTrayReset` is called when the tray asks for a reset, before it is made; it must not change from one render to the next.
 */
export function useLayout(onTrayReset?: () => void): LayoutController {
  const [file, setFile] = useState<LayoutFile | null>(null)
  const [display, setDisplay] = useState<DisplayInfo | null>(null)
  const [canUndoReset, setCanUndoReset] = useState(false)
  const fileRef = useRef<LayoutFile>(EMPTY_LAYOUT_FILE)
  const displayRef = useRef<DisplayInfo | null>(null)
  const undoRef = useRef<Undo | null>(null)
  const undoTimer = useRef<ReturnType<typeof setTimeout> | null>(null)
  // False until the saved layouts have arrived. Until then nothing may be changed or sent to be saved: main would take a file
  // that holds only this display's layout as the whole truth and drop every other display's.
  const loadedRef = useRef(false)

  const clearUndo = useCallback((): void => {
    if (undoTimer.current !== null) clearTimeout(undoTimer.current)
    undoTimer.current = null
    undoRef.current = null
    setCanUndoReset(false)
  }, [])

  /** The layout now in force for the current display; null until the display and the saved layouts are known. */
  const current = useCallback((): DisplayLayout | null => {
    const shown = displayRef.current
    if (shown === null || !loadedRef.current) return null
    return normalizeLayout(fileRef.current.displays[shown.key], shown)
  }, [])

  /** Keeps a new layout for the current display and sends all the layouts to main to be saved. */
  const commit = useCallback((next: DisplayLayout): void => {
    const shown = displayRef.current
    if (shown === null) return
    const nextFile = withDisplay(fileRef.current, shown.key, next)
    fileRef.current = nextFile
    setFile(nextFile)
    void window.ghcoach?.saveLayout(nextFile)
  }, [])

  const change = useCallback(
    (update: (layout: DisplayLayout, size: Size) => DisplayLayout): void => {
      const shown = displayRef.current
      const layout = current()
      if (shown === null || layout === null) return
      commit(update(layout, shown))
      clearUndo()
    },
    [clearUndo, commit, current]
  )

  const moveTile = useCallback(
    (id: TileId, rect: Rect, patch?: TilePatch) =>
      change((layout, size) => setTileRect(layout, id, rect, size, patch)),
    [change]
  )
  const fitTile = useCallback(
    (id: TileId) => change((layout, size) => fitInLayout(layout, id, size)),
    [change]
  )
  const hideTile = useCallback(
    (id: TileId) => change((layout) => hideInLayout(layout, id)),
    [change]
  )
  const showTile = useCallback(
    (id: TileId) => change((layout, size) => showInLayout(layout, id, size)),
    [change]
  )

  const reset = useCallback((): void => {
    const shown = displayRef.current
    const before = current()
    if (shown === null || before === null) return
    const fresh = defaultLayout(shown)
    // Already the default (for instance a second reset in a row): there is nothing to undo, and an undo of "nothing" would
    // replace the one that brings back the real layout.
    if (JSON.stringify(before) === JSON.stringify(fresh)) return
    commit(fresh)
    if (undoTimer.current !== null) clearTimeout(undoTimer.current)
    undoRef.current = { key: shown.key, layout: before }
    setCanUndoReset(true)
    undoTimer.current = setTimeout(clearUndo, UNDO_WINDOW_MS)
  }, [clearUndo, commit, current])

  const undoReset = useCallback((): void => {
    const undo = undoRef.current
    if (undo === null || displayRef.current?.key !== undo.key) return
    commit(undo.layout)
    clearUndo()
  }, [clearUndo, commit])

  useEffect(() => {
    const bridge = window.ghcoach
    let cancelled = false

    void (async () => {
      const [shown, saved] = bridge
        ? await Promise.all([bridge.getDisplay(), bridge.getLayout()])
        : [null, EMPTY_LAYOUT_FILE]
      if (cancelled) return
      fileRef.current = saved
      loadedRef.current = true
      setFile(saved)
      // A display pushed while the first answers were on their way is newer than the answer.
      if (displayRef.current === null) {
        displayRef.current = shown ?? windowDisplay()
        setDisplay(displayRef.current)
      }
    })()

    const stopDisplay = bridge?.onDisplay((info) => {
      // Windows announces the same display again for many reasons (a taskbar change, another monitor); only a different
      // display makes an undo meaningless.
      if (displayRef.current?.key !== info.key) clearUndo()
      displayRef.current = info
      setDisplay(info)
    })
    const stopCommand = bridge?.onCommand((command) => {
      if (command !== 'reset-layout') return
      onTrayReset?.()
      reset()
    })

    return () => {
      cancelled = true
      stopDisplay?.()
      stopCommand?.()
      if (undoTimer.current !== null) clearTimeout(undoTimer.current)
    }
  }, [clearUndo, onTrayReset, reset])

  const layout = useMemo(
    () =>
      file !== null && display !== null
        ? normalizeLayout(file.displays[display.key], display)
        : null,
    [file, display]
  )

  return {
    ready: layout !== null,
    display: display === null ? null : { width: display.width, height: display.height },
    layout,
    canUndoReset,
    moveTile,
    fitTile,
    hideTile,
    showTile,
    reset,
    undoReset
  }
}
