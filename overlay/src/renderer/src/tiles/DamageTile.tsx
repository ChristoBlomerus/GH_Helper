import type { TileSet } from '../../../shared/protocol'
import { percent, signed } from './format'
import { Note, ResumedNote, RowName, TileShell } from './parts'
import { Sparkline } from './Sparkline'

interface DamageTileProps {
  tile: TileSet['damage']
  /** The round the journal began at when the game was resumed mid-scenario; the totals start there. */
  resumedAtRound?: number | null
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
export function DamageTile({ tile, resumedAtRound }: DamageTileProps): React.JSX.Element {
  const dealt = (row: TileSet['damage']['rows'][number]): number =>
    row.effectiveDamage + row.overkill
  const widest = Math.max(0, ...tile.rows.map(dealt))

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
            <tr key={row.id}>
              <RowName name={row.name} isSummon={row.isSummon} />
              <td className="t-num t-col-bar">
                <span className="t-big t-amber">{row.effectiveDamage}</span>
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
              </td>
              <td className="t-num t-muted">{percent(row.overkillShare)}</td>
              <td className="t-num t-kills">{row.kills}</td>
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
        cards. Early: kills made before the enemy acted. Conv.: damage on enemies that died by next
        round. Luck: the modifier cards drawn, in damage above the deck’s average (+) or below it
        (−), summed over the attacks shown.
      </p>
      <ResumedNote resumedAtRound={resumedAtRound} />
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
