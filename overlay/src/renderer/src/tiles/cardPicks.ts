import type { TileSet } from '../../../shared/protocol'
import { oneDecimal } from './format'

export type CharacterCards = TileSet['cards']['characters'][number]
export type CardRow = CharacterCards['cards'][number]
export type Half = CardRow['top']
export type Side = 'top' | 'bottom'

/** One half of one card, as the Cards tile and its full view point at it. */
export interface Pick {
  card: CardRow
  side: Side
  half: Half
}

/** The piles a card can still be played from this round: the cards chosen for it and the hand. */
const PLAYABLE_PILES: readonly CardRow['pile'][] = ['round', 'hand']

/** Whether the card can still be played now; one in the discard, on the board or lost cannot be the best play. */
export function isPlayable(card: CardRow): boolean {
  return PLAYABLE_PILES.includes(card.pile)
}

function halvesOf(cards: readonly CardRow[]): Pick[] {
  return cards.filter(isPlayable).flatMap((card): Pick[] => [
    { card, side: 'top', half: card.top },
    { card, side: 'bottom', half: card.bottom }
  ])
}

/** The half with the highest score above zero. On a tie the one that keeps the card wins (fewer turns lost), then the earlier one. */
function best(cards: readonly CardRow[], score: (half: Half) => number): Pick | null {
  let chosen: Pick | null = null
  for (const pick of halvesOf(cards)) {
    const value = score(pick.half)
    if (value <= 0) continue
    if (chosen === null) {
      chosen = pick
      continue
    }
    const current = score(chosen.half)
    if (value > current || (value === current && pick.half.lostTurns < chosen.half.lostTurns)) {
      chosen = pick
    }
  }
  return chosen
}

/** The half with the most expected damage to one target. */
export function bestAttack(cards: readonly CardRow[]): Pick | null {
  return best(cards, (half) => half.damage)
}

/** The half with the most healing and shield together. */
export function bestSupport(cards: readonly CardRow[]): Pick | null {
  return best(cards, (half) => half.heal + half.shield)
}

/** What a half does, as short phrases in a fixed order: "4.9 damage", "move 3", "heal 3", "shield 1", "retaliate 1". */
export function halfParts(half: Half): string[] {
  const parts: string[] = []
  if (half.damage > 0) parts.push(`${oneDecimal(half.damage)} damage`)
  if (half.move > 0) parts.push(`move ${half.move}`)
  if (half.heal > 0) parts.push(`heal ${oneDecimal(half.heal)}`)
  if (half.shield > 0) parts.push(`shield ${oneDecimal(half.shield)}`)
  if (half.retaliate > 0) parts.push(`retaliate ${oneDecimal(half.retaliate)}`)
  return parts
}

/** Where the card goes after this half when it is not discarded, and the card-playing turns that costs; null for a discard. */
export function lossText(half: Half): string | null {
  if (half.pile === 'discard') return null
  const pile = half.pile === 'permanently-lost' ? 'permanently lost' : 'lost'
  if (half.lostTurns <= 0) return pile
  return `${pile}: −${half.lostTurns} ${half.lostTurns === 1 ? 'turn' : 'turns'}`
}

/** The game's ability type in words: `AddActiveBonus` as "add active bonus". */
export function effectName(type: string): string {
  return type.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase()
}
