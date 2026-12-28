import type { TileSet } from '../../../shared/protocol'
import { percent } from './format'
import { groupRowClass } from './groupRows'
import { Note, ResumedNote, RowName, TileShell } from './parts'
import { RecordMark } from './RecordMark'

interface SupportTileProps {
  tile: TileSet['support']
  /** The round the journal began at when the game was resumed mid-scenario; the totals start there. */
  resumedAtRound?: number | null
  /** The campaign's records (§4l): a star beside a shield or heal figure that beats its character's best. */
  records?: TileSet['records']
}

/** An assist figure keeps its colour only when there is something to show; a zero is muted like the other empty counts. */
function assistClass(base: string, value: number): string {
  if (value > 0) return base
  return `${base.split(' ')[0]} t-muted`
}

/** What the party did to keep itself standing: damage shielded, healing landed, and who took the hits. */
export function SupportTile({
  tile,
  resumedAtRound,
  records
}: SupportTileProps): React.JSX.Element {
  if (tile.rows.length === 0) {
    return (
      <TileShell id="support" title="Support">
        <Note>No shielding, healing or hits yet</Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="support" title="Support">
      <table className="t-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th scope="col" title="Damage shielded, by shields and items">
              Shield
            </th>
            <th scope="col" title="Healing landed: what was actually restored">
              Heal
            </th>
            <th scope="col" title="Cleanses: heals that removed poison or wound">
              Cleanse
            </th>
            <th
              scope="col"
              title="Recover: cards this character got back, from its own or others’ cards"
            >
              Recover
            </th>
            <th
              scope="col"
              title="Assist: shield, healing, cleanses and cards others got from this character’s cards"
            >
              Assist
            </th>
            <th scope="col" title="Wasted heals: healed a character who was already at full health">
              Wasted
            </th>
            <th
              scope="col"
              title="Tank share: the share of enemy hits on the party that landed on this character"
            >
              Tank
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.rows.map((row) => (
            <tr key={`${row.id}-${row.kind}`} className={groupRowClass(row)}>
              <RowName name={row.name} isSummon={row.isSummon} kind={row.kind} />
              <td className="t-num t-big t-steel">
                {row.damageShielded}
                {row.kind === 'character' && (
                  <RecordMark records={records} classId={row.id} stat="shielded" />
                )}
              </td>
              <td className="t-num t-big t-moss">
                {row.healingLanded}
                {row.kind === 'character' && (
                  <RecordMark records={records} classId={row.id} stat="healing" />
                )}
              </td>
              <td className="t-num t-big t-rose t-cleanses">{row.cleanses}</td>
              <td className="t-num t-big t-lilac t-recovered">{row.cardsRecovered}</td>
              <td className="t-num">
                <span className={assistClass('t-assist-shield t-steel', row.shieldAssist)}>
                  <span className="t-sr">Shield assist </span>
                  {row.shieldAssist}
                </span>
                <span className={assistClass('t-assist-heal t-moss', row.healAssist)}>
                  <span className="t-sr">Heal assist </span>
                  {row.healAssist}
                </span>
                <span className={assistClass('t-assist-cleanse t-rose', row.cleanseAssist)}>
                  <span className="t-sr">Cleanse assist </span>
                  {row.cleanseAssist}
                </span>
                <span className={assistClass('t-assist-recover t-lilac', row.recoverAssist)}>
                  <span className="t-sr">Recover assist </span>
                  {row.recoverAssist}
                </span>
              </td>
              <td className="t-num t-muted t-wasted">{row.wastedHeals}</td>
              <td className="t-num">
                {percent(row.tankShareHits)}
                {row.tankShareDamage !== null && (
                  <span className="t-sub">
                    {row.tankDamage} damage ({percent(row.tankShareDamage)})
                  </span>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="t-foot t-muted">
        Cleanse: removed poison or wound. Recover: cards this character got back. Assist: shield
        (blue), healing (green), cleanses (pink) and recovered cards (violet) others got from this
        character’s cards; they keep their own figures too, and the first play of a card this
        character brought back counts for it as well. Wasted: healed at full health. Tank: share of
        enemy hits taken, and under it the damage they did to this character (health lost, after
        shields) with its share of the party’s.
        {tile.rows.some((row) => row.kind === 'total') &&
          ' Total: a character with its summons added together.'}
      </p>
      <ResumedNote resumedAtRound={resumedAtRound} />
    </TileShell>
  )
}
