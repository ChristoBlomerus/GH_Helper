import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES, type UnavailableNote } from './availability'
import { oneDecimal, percent } from './format'
import { Note, RowName, TileShell } from './parts'

interface ThreatTileProps {
  tile: TileSet['threat']
}

type ThreatRow = TileSet['threat']['rows'][number]

const UNAVAILABLE = new Map<string, UnavailableNote>([
  ...UNAVAILABLE_NOTES,
  [
    'no-map',
    {
      text: 'Waiting for the board from the game. The plugin writes it when a scenario starts.',
      tone: 'quiet'
    }
  ]
])

/** From this chance of going down a character is marked in danger red. */
const DANGER = 0.25

/** The monster kinds behind a character's damage as one line: `Inox Guard 4.5, Hound 1.8`. */
function sourcesLine(row: ThreatRow): string {
  return row.sources.map((source) => `${source.name} ${oneDecimal(source.expected)}`).join(', ')
}

function monstersLeft(count: number): string {
  return `${count} ${count === 1 ? 'monster' : 'monsters'} still to act`
}

/**
 * What the monsters still to act this round are expected to do to each character: the damage, the chance of being hit at all, and the
 * chance of going down. A forecast from the monster AI over the cards each deck may still draw, so it shows odds, not a promise.
 */
export function ThreatTile({ tile }: ThreatTileProps): React.JSX.Element {
  const unavailable = UNAVAILABLE.get(tile.availability)
  if (unavailable !== undefined) {
    return (
      <TileShell id="threat" title="Threat">
        <Note tone={unavailable.tone}>{unavailable.text}</Note>
      </TileShell>
    )
  }
  if (tile.acting === 0) {
    return (
      <TileShell id="threat" title="Threat">
        <Note>No monsters left to act this round</Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="threat" title="Threat">
      <table className="t-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th scope="col" title="Current health">
              HP
            </th>
            <th scope="col" title="Expected damage this round from the monsters still to act">
              Expected
            </th>
            <th scope="col" title="Chance of taking any damage this round">
              Hit
            </th>
            <th scope="col" title="Chance the damage is at least the character’s health">
              Down
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.rows.map((row) => (
            <tr key={row.id}>
              <RowName name={row.name} isSummon={row.isSummon} detail={sourcesLine(row)} />
              <td className="t-num t-hp">{row.health}</td>
              <td
                className={
                  row.expected > 0
                    ? 't-num t-big t-amber t-expected'
                    : 't-num t-big t-muted t-expected'
                }
              >
                {oneDecimal(row.expected)}
              </td>
              <td className="t-num t-hit">{percent(row.chanceHit)}</td>
              <td
                className={row.chanceDown >= DANGER ? 't-num t-big t-blood t-down' : 't-num t-down'}
              >
                {percent(row.chanceDown)}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
      {tile.modelledShare < 1 && (
        <Note tone="warn">
          Covers {percent(tile.modelledShare)} of the cards the monsters may draw; the rest are left
          out, so the damage is higher.
        </Note>
      )}
      <p className="t-foot t-muted">
        {monstersLeft(tile.acting)}. Expected damage this round before shields, from the monster AI
        over the cards each deck may still draw. Down: the chance it takes the character’s health (
        {percent(DANGER)} or more is marked).
      </p>
    </TileShell>
  )
}
