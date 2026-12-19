/** The IPC channels the main process pushes the host's data to the page on (the overlay mode has its own, in overlayMode.ts). */
export const STATE_CHANNEL = 'ghcoach:state'
export const STATUS_CHANNEL = 'ghcoach:status'
/** Pushed: the party classes' cards as rows of words, icons and numbers; the latest is sent again when the page loads. */
export const CATALOGUE_CHANNEL = 'ghcoach:catalogue'
/** Pushed: which display the overlay is on (and so which saved layout applies). */
export const DISPLAY_CHANNEL = 'ghcoach:display'
/** Pushed: a layout command from the tray menu. */
export const COMMAND_CHANNEL = 'ghcoach:command'
/** Pushed: where the "What should I do next?" question has got to (asking, the answer, or why there is none). */
export const ASK_CHANNEL = 'ghcoach:ask'
/** Pushed: which cards the plugin is told to list, and whether a choice can reach it yet (the toolbar's copy of the tray's choice). */
export const CARD_SHARING_CHANNEL = 'ghcoach:card-sharing'
/** The page asks for the choice main holds: the push at page load can come before the page listens. */
export const CARD_SHARING_GET_CHANNEL = 'ghcoach:card-sharing:get'
/** Page sends a choice (`yours`, `all` or `none`); main writes it for the plugin and answers whether it was made. */
export const CARD_SHARING_SET_CHANNEL = 'ghcoach:card-sharing:set'
/** Page asks, main answers: which display the overlay is on right now. */
export const DISPLAY_GET_CHANNEL = 'ghcoach:display:get'
/** The page asks for the catalogue main holds: the push at page load can come before the page listens, and the host sends it once. */
export const CATALOGUE_GET_CHANNEL = 'ghcoach:catalogue:get'
/** Page asks, main answers: the saved layouts. */
export const LAYOUT_GET_CHANNEL = 'ghcoach:layout:get'
/** Page sends a layout to be saved; main answers whether it was accepted. */
export const LAYOUT_SAVE_CHANNEL = 'ghcoach:layout:save'
