/** The IPC channels the main process pushes the host's data to the page on (the overlay mode has its own, in overlayMode.ts). */
export const STATE_CHANNEL = 'ghcoach:state'
export const STATUS_CHANNEL = 'ghcoach:status'
/** Pushed: which display the overlay is on (and so which saved layout applies). */
export const DISPLAY_CHANNEL = 'ghcoach:display'
/** Pushed: a layout command from the tray menu. */
export const COMMAND_CHANNEL = 'ghcoach:command'
/** Pushed: where the "What should I do next?" question has got to (asking, the answer, or why there is none). */
export const ASK_CHANNEL = 'ghcoach:ask'
/** Page asks, main answers: which display the overlay is on right now. */
export const DISPLAY_GET_CHANNEL = 'ghcoach:display:get'
/** Page asks, main answers: the saved layouts. */
export const LAYOUT_GET_CHANNEL = 'ghcoach:layout:get'
/** Page sends a layout to be saved; main answers whether it was accepted. */
export const LAYOUT_SAVE_CHANNEL = 'ghcoach:layout:save'
