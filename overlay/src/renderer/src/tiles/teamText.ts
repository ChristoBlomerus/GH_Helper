import type { TileSet } from '../../../shared/protocol'
import { DASH, percent } from './format'

type Team = TileSet['team']
export type TeamRow = Team['rows'][number]
export type TeamHelped = TeamRow['helped']

/** One thing a character did for the others, with its own unit as the word after the figure. */
export interface HelpedPart {
  key: keyof TeamHelped
  label: string
  value: number
}

/** In the order the figures are shown; each is in a different unit, so they are never added together. */
const HELPED_LABELS: readonly (readonly [keyof TeamHelped, string])[] = [
  ['healingGiven', 'healed'],
  ['shieldAssist', 'shielded'],
  ['damageAssist', 'damage'],
  ['healAssist', 'healing'],
  ['cleanseAssist', 'cleanses'],
  ['recoverAssist', 'cards back'],
  ['controlledDamage', 'controlled damage'],
  ['killsBeforeAct', 'early kills']
]

/** What a character did for the others: the figures that are above zero, in a fixed order. */
export function helpedParts(helped: TeamHelped): HelpedPart[] {
  return HELPED_LABELS.map(([key, label]) => ({ key, label, value: helped[key] })).filter(
    (part) => part.value > 0
  )
}

/** "2 of 7" turns that were selfish, or a dash when none of the character's turns has been judged. */
export function selfishText(row: TeamRow): string {
  return row.judgedTurns === 0 ? DASH : `${row.selfishTurns} of ${row.judgedTurns}`
}

/** The party's or a character's teamwork as a percent, or a dash while nothing has been judged. */
export function teamworkText(value: number | null): string {
  return percent(value)
}

/** How far the judging has got, in words. */
export function judgedText(judged: number): string {
  if (judged === 0) return 'No turns have been judged yet.'
  return judged === 1 ? '1 turn judged.' : `${judged} turns judged.`
}

/** The turns still being judged, or null when there are none: the advisor does them one at a time once they are over. */
export function pendingText(pending: number): string | null {
  if (pending <= 0) return null
  return pending === 1 ? 'Judging 1 more turn…' : `Judging ${pending} more turns…`
}
