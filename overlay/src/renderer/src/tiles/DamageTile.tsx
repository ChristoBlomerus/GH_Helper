import type { TileSet } from '../../../shared/protocol'
import { oneDecimal, percent, signed } from './format'
import { groupRowClass } from './groupRows'
import { Note, ResumedNote, RowName, TileShell } from './parts'
import { RecordMark } from './RecordMark'
import { Sparkline } from './Sparkline'

interface DamageTileProps {
  tile: TileSet['damage']
  /** The round the journal began at when the game was resumed mid-scenario; the totals start there. */
  resumedAtRound?: number | null
  /** The full view: the ledger of Poison and Wound under the table (§4i). */
  full?: boolean
  /** The campaign's records (§4l): a star beside a damage or kill figure that beats its character's best. */
  records?: TileSet['records']
}

type ConditionRow = TileSet['damage']['conditions'][number]

/** What an applier's Poison and Wound did, as a row's second line: "of which Poison 23 · Wound 6"; nothing when they did none. */
function conditionSummary(rows: readonly ConditionRow[], id: string): string | undefined {
  const parts = rows.filter((row) => row.id === id && row.damage > 0)
  return parts.length === 0
    ? undefined
    : `of which ${parts.map((row) => `${row.condition} ${row.damage}`).join(' · ')}`
}

function ConditionsTable({
  title,
  testId,
  rows
}: {
  title: string
  testId: string
  rows: readonly ConditionRow[]
}): React.JSX.Element | null {
  if (rows.length === 0) return null
  return (
    <section className="t-conditions" data-testid={testId} aria-label={title}>
      <h3 className="t-conditions__title">{title}</h3>
      <table className="t-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Applier and condition</span>
            </th>
            <th scope="col" title="Times it was put on a figure">
              Put on
            </th>
            <th scope="col" title="Rounds it was on a figure, added up over the figures">
              Rounds
            </th>
            <th scope="col" title="Effective damage it did">
              Damage
            </th>
            <th scope="col" title="Damage a round it was on">
              A round
            </th>
            <th scope="col" title="Times it was taken off before the figure died">
              Cured
            </th>
          </tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={`${row.id}-${row.condition}`}>
              <RowName name={row.name} isSummon={row.isSummon} detail={row.condition} />
              <td className="t-num">{row.putOn}</td>
              <td className="t-num">{row.roundsActive}</td>
              <td className="t-num t-amber">{row.damage}</td>
              <td className="t-num">{oneDecimal(row.perRound)}</td>
              <td className="t-num t-muted">{row.cured}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </section>
  )
}

/** Good luck is green, bad luck is red; a dash or a figure that rounds to nothing stays plain. */
function luckClass(luck: number | null): string {
  const shown = signed(luck)
  if (luck === null || shown === '0') return 't-luck'
  return luck > 0 ? 't-luck t-moss' : 't-luck t-blood'
}

/**
 * Who is making the damage count. The bar behind each figure is what was dealt: the solid part is what removed health, the striped
 * tail is overkill, so a row that is mostly stripes was mostly wasted.
 */
export function DamageTile({
  tile,
  resumedAtRound,
  full = false,
  records
}: DamageTileProps): React.JSX.Element {
  const dealt = (row: TileSet['damage']['rows'][number]): number =>
    row.effectiveDamage + row.overkill
  // A total adds its group up, so it would dwarf the rows it is made of: the bars are scaled to the rows that are not totals.
  const widest = Math.max(0, ...tile.rows.filter((row) => row.kind !== 'total').map(dealt))

  const hasTotals = tile.rows.some((row) => row.kind === 'total')

  if (widest === 0) {
    return (
      <TileShell id="damage" title="Damage">
        <Note>No damage yet</Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="damage" title="Damage">
      <table className="t-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th scope="col" className="t-col-bar" title="Effective damage: what removed health">
              Damage
            </th>
            <th
              scope="col"
              title="Overkill: damage beyond what was needed, as a share of all dealt"
            >
              Over
            </th>
            <th scope="col" title="Kills">
              Kills
            </th>
            <th scope="col" title="Assist: damage others dealt with this character’s cards">
              Assist
            </th>
            <th scope="col" title="Share of kills made before the enemy had acted">
              Early
            </th>
            <th
              scope="col"
              title="Share of damage that went to enemies that died by the next round"
            >
              Conv.
            </th>
            <th scope="col" title="Luck: modifier cards drawn minus what the deck gives on average">
              Luck
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.rows.map((row) => (
            <tr key={`${row.id}-${row.kind}`} className={groupRowClass(row)}>
              <RowName
                name={row.name}
                isSummon={row.isSummon}
                kind={row.kind}
                detail={
                  row.kind === 'total' ? undefined : conditionSummary(tile.conditions, row.id)
                }
              />
              <td className="t-num t-col-bar">
                <span className="t-big t-amber">{row.effectiveDamage}</span>
                {row.kind === 'character' && (
                  <RecordMark records={records} classId={row.id} stat="damage" />
                )}
                {row.kind !== 'total' && (
                  <span className="t-bar" aria-hidden="true">
                    <span
                      className="t-bar__fill"
                      style={{ width: `${(row.effectiveDamage / widest) * 100}%` }}
                    />
                    <span
                      className="t-bar__over"
                      style={{ width: `${(row.overkill / widest) * 100}%` }}
                    />
                  </span>
                )}
              </td>
              <td className="t-num t-muted">{percent(row.overkillShare)}</td>
              <td className="t-num t-kills">
                {row.kills}
                {row.kind === 'character' && (
                  <RecordMark records={records} classId={row.id} stat="kills" />
                )}
              </td>
              <td className="t-num">
                <span className={row.damageAssist > 0 ? 't-assist t-amber' : 't-assist t-muted'}>
                  {row.damageAssist}
                </span>
              </td>
              <td className="t-num">{percent(row.killsBeforeActShare)}</td>
              <td className="t-num">{percent(row.conversion)}</td>
              <td className="t-num">
                <span className={luckClass(row.luck)}>{signed(row.luck)}</span>
                {row.luckAttacks > 0 && (
                  <span className="t-sub">
                    {row.luckAttacks} {row.luckAttacks === 1 ? 'attack' : 'attacks'}
                  </span>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="t-foot t-muted">
        Over: damage beyond what was needed. Assist: damage others dealt with this character’s
        cards, including the first play of a card it brought back. Early: kills made before the
        enemy acted. Conv.: damage on enemies that died by next round. Luck: the modifier cards
        drawn, in damage above the deck’s average (+) or below it (−), summed over the attacks
        shown.
        {hasTotals &&
          ' Total: a character with its summons and controlled monsters added together.'}
      </p>
      <ResumedNote resumedAtRound={resumedAtRound} />
      {full && (
        <>
          <ConditionsTable
            title="What the party’s Poison and Wound did"
            testId="damage-conditions"
            rows={tile.conditions}
          />
          <ConditionsTable
            title="What the monsters’ Poison and Wound did to your side"
            testId="damage-taken"
            rows={tile.taken}
          />
          {(tile.conditions.length > 0 || tile.taken.length > 0) && (
            <p className="t-foot t-muted">
              Damage here is already in the figures above: Wound ticks, and the part of each hit
              that Poison added. Rounds are added up over the figures it was on. “Unknown” is a
              condition that was already on when the journal began.
            </p>
          )}
        </>
      )}
      <div className="t-spark-row">
        <span className="t-muted">Party damage by round</span>
        <Sparkline
          values={tile.byRound}
          firstRound={tile.firstRound}
          label="Party effective damage per round"
        />
      </div>
    </TileShell>
  )
}
