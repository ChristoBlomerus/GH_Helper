import { DISPLAY_GET_CHANNEL, LAYOUT_GET_CHANNEL, LAYOUT_SAVE_CHANNEL } from '../shared/channels'
import { EMPTY_LAYOUT_FILE, type DisplayInfo, type LayoutFile } from '../shared/layout'
import type { LayoutStore } from './layoutStore'

/** The part of an Electron invoke event used here: who sent it. */
export interface IpcEventLike {
  sender: unknown
}
export type IpcHandler = (event: IpcEventLike, ...args: unknown[]) => unknown

/** The part of Electron's `ipcMain` used here, so tests don't need Electron. */
export interface IpcMainLike {
  handle(channel: string, handler: IpcHandler): unknown
}

interface LayoutIpcDeps {
  /** True only for the overlay's own page: nothing else that gets hold of the channel names is answered. */
  owns(sender: unknown): boolean
  display(): DisplayInfo
  store: Pick<LayoutStore, 'current' | 'accept'>
}

/**
 * The questions the page may ask main: which display it is on, the saved layouts, and "please save this layout".
 * Everything it sends is validated by the store; a sender that isn't the overlay page gets an empty answer.
 */
export function registerLayoutIpc(ipc: IpcMainLike, deps: LayoutIpcDeps): void {
  ipc.handle(DISPLAY_GET_CHANNEL, (event): DisplayInfo | null =>
    deps.owns(event.sender) ? deps.display() : null
  )
  ipc.handle(LAYOUT_GET_CHANNEL, (event): LayoutFile =>
    deps.owns(event.sender) ? deps.store.current : EMPTY_LAYOUT_FILE
  )
  ipc.handle(LAYOUT_SAVE_CHANNEL, (event, layout): boolean =>
    deps.owns(event.sender) ? deps.store.accept(layout) : false
  )
}
