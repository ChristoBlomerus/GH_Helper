import type { AppStatus } from './appStatus'
import type { AskView } from './ask'
import type { DisplayInfo, LayoutCommand, LayoutFile } from './layout'
import type { OverlayMode } from './overlayMode'
import type { StateMessage } from './protocol'

/**
 * What the preload script exposes to the renderer as `window.ghcoach`. A fixed list of calls: there is no generic send or invoke.
 * Each `on...` call returns a function that stops listening. The main process also pushes the current value when the page loads,
 * so a page never starts blank.
 */
export interface GhCoachApi {
  /** Every overlay mode change. */
  onMode(callback: (mode: OverlayMode) => void): () => void
  /** The host's tiles (at most four times a second). */
  onState(callback: (state: StateMessage) => void): () => void
  /** The host process and journal status. */
  onStatus(callback: (status: AppStatus) => void): () => void
  /** Which display the overlay is on, whenever it changes. */
  onDisplay(callback: (display: DisplayInfo) => void): () => void
  /** A layout command from the tray menu. */
  onCommand(callback: (command: LayoutCommand) => void): () => void
  /** Where the "What should I do next?" question has got to; the key is pressed in the game, so main owns it, not the page. */
  onAsk(callback: (view: AskView) => void): () => void
  /** Which display the overlay is on now (null if main cannot say). Never rejects. */
  getDisplay(): Promise<DisplayInfo | null>
  /** The saved layouts (empty if there are none or the file was unusable). Never rejects. */
  getLayout(): Promise<LayoutFile>
  /** Asks main to save the layouts (debounced there); says whether main accepted them. Never rejects. */
  saveLayout(layout: LayoutFile): Promise<boolean>
}
