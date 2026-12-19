import { cardSharingSchema, type CardSharing, type CardSharingView } from '../shared/cardSharing'
import { CARD_SHARING_GET_CHANNEL, CARD_SHARING_SET_CHANNEL } from '../shared/channels'
import type { IpcMainLike } from './layoutIpc'

interface SharingIpcDeps {
  /** True only for the overlay's own page: nothing else that gets hold of the channel names is answered. */
  owns(sender: unknown): boolean
  /** The choice and whether it can reach the plugin yet. */
  view(): CardSharingView
  /** Tells the plugin and saves the choice (the same call as the tray's); false when it could not. */
  choose(mode: CardSharing): Promise<boolean>
}

/**
 * The toolbar's copy of the tray's "Cards shared" choice (docs/phase-4-plan.md §4c C8): the page may ask what the choice is, and ask for
 * another. What it sends is checked here as it is in the bridge; a sender that isn't the overlay page gets no answer and changes nothing.
 */
export function registerSharingIpc(ipc: IpcMainLike, deps: SharingIpcDeps): void {
  ipc.handle(CARD_SHARING_GET_CHANNEL, (event): CardSharingView | null =>
    deps.owns(event.sender) ? deps.view() : null
  )
  ipc.handle(CARD_SHARING_SET_CHANNEL, async (event, mode): Promise<boolean> => {
    if (!deps.owns(event.sender)) return false
    const parsed = cardSharingSchema.safeParse(mode)
    return parsed.success ? deps.choose(parsed.data) : false
  })
}
