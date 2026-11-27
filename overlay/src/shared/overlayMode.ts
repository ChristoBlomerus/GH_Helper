/**
 * What the overlay is doing (docs/phase-1-plan.md §3.3):
 * - hidden: the window is not shown
 * - view: tiles are shown and every mouse click passes through to the game
 * - edit: tiles can be dragged and resized; the window takes mouse events but still never takes keyboard focus
 */
export type OverlayMode = 'hidden' | 'view' | 'edit'

/** The one IPC channel the main process pushes the mode on. */
export const OVERLAY_MODE_CHANNEL = 'overlay:mode'

const MODES: readonly string[] = ['hidden', 'view', 'edit']

export function isOverlayMode(value: unknown): value is OverlayMode {
  return typeof value === 'string' && MODES.includes(value)
}

/** F9: show or hide the overlay. Hiding also ends edit mode. */
export function toggleVisibility(mode: OverlayMode): OverlayMode {
  return mode === 'hidden' ? 'view' : 'hidden'
}

/** Shift+F9: start or finish editing the layout. Starting it shows a hidden overlay. */
export function toggleEdit(mode: OverlayMode): OverlayMode {
  return mode === 'edit' ? 'view' : 'edit'
}
