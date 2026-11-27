/** What a figure shows when there is nothing to show yet (a share with nothing to divide, no phase). */
export const DASH = '—'

/** A fraction from 0 to 1 as a whole percent. */
export function percent(ratio: number | null): string {
  return ratio === null ? DASH : `${Math.round(ratio * 100)}%`
}

/** One decimal place, without a trailing `.0`. */
export function oneDecimal(value: number | null): string {
  return value === null ? DASH : String(Number(value.toFixed(1)))
}

/** A signed figure to one decimal place: `+1.5`, `−2` (a true minus sign, as the other tiles use), and plain `0` when it rounds to nothing. */
export function signed(value: number | null): string {
  if (value === null) return DASH
  const rounded = Number(value.toFixed(1))
  if (rounded === 0) return '0'
  return rounded > 0 ? `+${rounded}` : `−${Math.abs(rounded)}`
}

/** `SelectAbilityCardsOrLongRest` as "Select ability cards or long rest". */
export function humanizePhase(phase: string | null): string {
  if (phase === null || phase === '') return DASH
  const words = phase.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase()
  return words.charAt(0).toUpperCase() + words.slice(1)
}

const FACTION_LABELS = new Map([
  ['enemy', 'Enemies'],
  ['enemy2', 'Second enemies'],
  ['ally', 'Allies'],
  ['neutral', 'Neutral']
])

/** The host's faction names (`enemy`, `enemy2`, `ally`, `neutral`) as the sides of the board; a name it does not know is shown as sent. */
export function factionLabel(faction: string): string {
  const known = FACTION_LABELS.get(faction)
  if (known !== undefined) return known
  if (faction === '') return DASH
  return faction.charAt(0).toUpperCase() + faction.slice(1)
}
