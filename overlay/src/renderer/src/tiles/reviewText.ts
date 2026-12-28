import type { ReviewKind, ReviewVerdict, TileSet } from '../../../shared/protocol'
import { oneDecimal } from './format'

export type ReviewRow = TileSet['review']['rows'][number]
export type ReviewLine = NonNullable<TileSet['review']['line']>

/** How the tile calls a moment: the cards taken into the round, or a character's turn. */
export const KIND_LABELS: Record<ReviewKind, string> = {
  choice: 'cards chosen',
  turn: 'turn'
}

export type VerdictTone = 'moss' | 'amber' | 'plain'

export interface VerdictChip {
  text: string
  tone: VerdictTone
}

/**
 * The chip on a moment: `same`, how far ahead the advice was, how far ahead what was played was, or that the advisor never ranked it
 * (docs/phase-4-plan.md §4f). The gap is in health, which is what the advisor scores in.
 */
export function verdictChip(row: ReviewRow): VerdictChip {
  const verdict: ReviewVerdict = row.verdict
  switch (verdict) {
    case 'same':
      return { text: 'same', tone: 'moss' }
    case 'advice':
      return { text: `advice +${oneDecimal(row.gap)}`, tone: 'amber' }
    case 'yours':
      return { text: `yours +${oneDecimal(-row.gap)}`, tone: 'moss' }
    case 'unweighed':
      return { text: 'not weighed', tone: 'plain' }
  }
}

/** Where the advisor ranked what was played, when it ranked it: "2nd of 6". */
export function rankText(row: ReviewRow): string | null {
  if (row.rank === 0 || row.of === 0) return null
  return `${ordinal(row.rank)} of ${row.of}`
}

function ordinal(value: number): string {
  const lastTwo = value % 100
  if (lastTwo >= 11 && lastTwo <= 13) return `${value}th`
  switch (value % 10) {
    case 1:
      return `${value}st`
    case 2:
      return `${value}nd`
    case 3:
      return `${value}rd`
    default:
      return `${value}th`
  }
}

function times(count: number): string {
  if (count === 1) return 'once'
  if (count === 2) return 'twice'
  return `${count} times`
}

/**
 * The scenario in one line, not a grade (docs/phase-4-plan.md §4f): how many moments were played as advised, how far ahead the advice
 * was in all, how often what was played was ahead of it, and how many the advisor never ranked.
 */
export function lineText(line: ReviewLine): string {
  const parts = [`As advised ${line.asAdvised} of ${line.moments}`]
  if (line.adviceBetter > 0) parts.push(`advice ahead by ${oneDecimal(line.gap)} in all`)
  if (line.adviceBetter > 1) {
    parts.push(`most in round ${line.largestRound} (${oneDecimal(line.largestGap)})`)
  }
  if (line.yoursBetter > 0) parts.push(`your plays ahead ${times(line.yoursBetter)}`)
  if (line.unweighed > 0) parts.push(`${line.unweighed} not weighed`)
  return parts.join(' · ')
}

type Results = NonNullable<ReviewRow['actual']>

/**
 * What a turn did, with what was expected of it beside each figure when that is known (docs/phase-4-plan.md §4f decision 4): "dealt 7
 * (expected 5.4) · kills 1 (1.2) · healed 0 (0) · party took 3 (2.1)". Actual less expected is luck plus the model's error, so this is
 * not a verdict.
 */
export function figuresText(actual: Results, expected: Results | null): string {
  const pair = (label: string, did: number, was: number | undefined, say = ''): string =>
    was === undefined
      ? `${label} ${oneDecimal(did)}`
      : `${label} ${oneDecimal(did)} (${say}${oneDecimal(was)})`
  return [
    pair('dealt', actual.damage, expected?.damage, 'expected '),
    pair('kills', actual.kills, expected?.kills),
    pair('healed', actual.healing, expected?.healing),
    pair('party took', actual.taken, expected?.taken)
  ].join(' · ')
}

/** Your turns in the scenario in one line, after the scenario's own; null when no turn has both figures. */
export function turnsText(line: ReviewLine): string | null {
  return line.actual === null ? null : `Your turns: ${figuresText(line.actual, line.predicted)}`
}

/** The rows of the latest round the review has reached: what the tile shows, where the full view shows every round. */
export function latestRound(rows: readonly ReviewRow[]): ReviewRow[] {
  const latest = rows[0]?.round
  return latest === undefined ? [] : rows.filter((row) => row.round === latest)
}

/** The rows grouped by round, in the order given (the host sends the latest first). */
export function byRound(rows: readonly ReviewRow[]): { round: number; rows: ReviewRow[] }[] {
  const groups: { round: number; rows: ReviewRow[] }[] = []
  for (const row of rows) {
    const last = groups[groups.length - 1]
    if (last?.round === row.round) last.rows.push(row)
    else groups.push({ round: row.round, rows: [row] })
  }
  return groups
}

/** What the tile says while it has no rows, or while more are coming. */
export function pendingText(pending: number): string | null {
  if (pending <= 0) return null
  return pending === 1 ? 'Judging 1 more moment…' : `Judging ${pending} more moments…`
}
