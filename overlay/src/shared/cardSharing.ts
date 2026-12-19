import { z } from 'zod'

/**
 * Whose cards the game plugin lists in the journal (docs/phase-4-plan.md §4c), the same three modes as the plugin's
 * `[Honesty] CardSharing`: your own characters' (offline, everyone's), every character's (online too, which is how an ally's cards
 * reach the overlay), or counts only.
 */
export const CARD_SHARING_MODES = ['yours', 'all', 'none'] as const
export const cardSharingSchema = z.enum(CARD_SHARING_MODES)
export type CardSharing = z.infer<typeof cardSharingSchema>

/** What the plugin does until the overlay chooses. */
export const DEFAULT_CARD_SHARING: CardSharing = 'yours'

/** The names in the tray and the toolbar. */
export const CARD_SHARING_LABELS: Readonly<Record<CardSharing, string>> = {
  yours: 'Yours',
  all: 'Everyone’s',
  none: 'Nobody’s'
}

/** What the toolbar shows of the choice (docs/phase-4-plan.md §4c C8): the mode, and whether a choice can reach the plugin yet. */
export const cardSharingViewSchema = z.object({
  mode: cardSharingSchema,
  /** The plugin's folder is known, so a choice can be written for it; the choice is disabled, with a hint, until then. */
  canChoose: z.boolean()
})
export type CardSharingView = z.infer<typeof cardSharingViewSchema>
