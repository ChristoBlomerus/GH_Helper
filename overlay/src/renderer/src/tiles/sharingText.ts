/**
 * What the tiles say about whose cards the plugin wrote (docs/phase-4-plan.md §4c C8): `sharing` is the live line's `yours`, `all` or `none`,
 * and null when the line says nothing (an older plugin), which reads as `yours`.
 */
export type Sharing = string | null | undefined

/** Every player's cards are listed, because the choice in the tray or the toolbar says so. */
export function allHandsShared(sharing: Sharing): boolean {
  return sharing === 'all'
}

export const ALL_HANDS_NOTE =
  'All hands shared: every player’s cards are listed. A character marked ally is another player’s; the advice is for yours.'

export const ALL_HANDS_PLAN_NOTE =
  'All hands shared: your allies’ cards are listed, so a plan keeps the cards an ally has already chosen and only suggests the rest.'

/** Why a character's cards are not listed. */
export function hiddenCardsText(sharing: Sharing): string {
  return sharing === 'none'
    ? 'Cards hidden: card sharing is off (tray, Game plugin, or the toolbar)'
    : 'Cards hidden (co-op: only your own are shown)'
}

/** Why a character's modifier deck is not listed. */
export function hiddenDeckText(sharing: Sharing): string {
  return sharing === 'none'
    ? 'Hidden: card sharing is off (tray, Game plugin, or the toolbar).'
    : 'Hidden in co-op: only your own deck is shown.'
}

/** The line under a character's name when it is another player's. */
export function allyDetail(yours: boolean): string | undefined {
  return yours ? undefined : 'ally'
}
