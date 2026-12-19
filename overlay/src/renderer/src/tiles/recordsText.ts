import type { TileSet } from '../../../shared/protocol'

type Records = TileSet['records']

export type RecordFigure = Records['characters'][number]['figures'][number]

/** What each stat is called on the Records page. */
const STAT_LABELS = new Map<string, string>([
  ['damage', 'Damage dealt'],
  ['kills', 'Kills'],
  ['killsBeforeAct', 'Kills before the enemy acted'],
  ['biggestHit', 'Biggest single hit'],
  ['damageInRound', 'Most damage in a round'],
  ['healing', 'Healing landed'],
  ['shielded', 'Damage shielded'],
  ['assists', 'Assists'],
  ['conditionDamage', 'Damage from conditions'],
  ['damageTaken', 'Damage taken'],
  ['xp', 'XP']
])

/** A stat where more is not better: a new high of it is not something to mark. */
const NOT_CELEBRATED = new Set(['damageTaken'])

export function statLabel(stat: string): string {
  return STAT_LABELS.get(stat) ?? stat
}

/** One character's figure for a stat, or null when the host sent none (records off, or the class is not in the party). */
export function figureOf(
  records: Records | undefined,
  classId: string,
  stat: string
): RecordFigure | null {
  const character = records?.characters.find((candidate) => candidate.classId === classId)
  return character?.figures.find((figure) => figure.stat === stat) ?? null
}

/** The star's tooltip: what the figure is now and what it beat. */
export function recordNote(figure: RecordFigure): string {
  return `New record: ${figure.now} (was ${figure.best ?? 0})`
}

export interface NewRecord {
  classId: string
  name: string
  stat: string
  label: string
  now: number
  was: number
}

/** The figures that beat their character's best in this scenario so far, in the order of the party and of the stats. */
export function newRecords(records: Records | undefined): NewRecord[] {
  if (records === undefined) return []
  return records.characters.flatMap((character) =>
    character.figures
      .filter((figure) => figure.isNew && !NOT_CELEBRATED.has(figure.stat))
      .map((figure) => ({
        classId: character.classId,
        name: character.name,
        stat: figure.stat,
        label: statLabel(figure.stat),
        now: figure.now,
        was: figure.best ?? 0
      }))
  )
}

/** "New record: Berserker, Damage dealt 21 (was 18)". */
export function newRecordLine(record: NewRecord): string {
  return `${record.name}: ${record.label} ${record.now} (was ${record.was})`
}

/** How many scenarios the figures are set against, in words. */
export function playedText(played: number): string {
  if (played === 0)
    return 'No finished scenario on record yet: the first one sets the figures to beat.'
  return played === 1
    ? 'Set against 1 finished scenario of this campaign.'
    : `Set against ${played} finished scenarios of this campaign.`
}
