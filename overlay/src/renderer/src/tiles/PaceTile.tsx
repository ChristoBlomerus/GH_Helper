import type { TileSet } from '../../../shared/protocol'
import { oneDecimal } from './format'
import { Note, TileShell } from './parts'

interface PaceTileProps {
  tile: TileSet['pace']
}

type PaceRow = TileSet['pace']['rows'][number]

/** Active cards that come back to the discard pile when their bonus ends; the others are lost then and count as pending lost. */
function returning(row: PaceRow): number {
  return Math.max(0, row.active - row.activeLost)
}

/**
 * The card strip: hand, discard, the cards on the board and lost as one bar, so a shrinking deck is something you see rather than read.
 * Active cards that will be lost sit after the lost pile, striped like the overkill in Damage: not lost yet.
 */
function CardStrip({ row }: { row: PaceRow }): React.JSX.Element {
  return (
    <span className="t-strip" aria-hidden="true">
      {row.hand > 0 && <span className="t-strip__hand" style={{ flexGrow: row.hand }} />}
      {row.discard > 0 && <span className="t-strip__discard" style={{ flexGrow: row.discard }} />}
      {returning(row) > 0 && (
        <span className="t-strip__active" style={{ flexGrow: returning(row) }} />
      )}
      {row.lost > 0 && <span className="t-strip__lost" style={{ flexGrow: row.lost }} />}
      {row.activeLost > 0 && (
        <span className="t-strip__pending" style={{ flexGrow: row.activeLost }} />
      )}
    </span>
  )
}

/**
 * How long each character's cards will last. "Turns left" is the most the cards can still pay for, so the character with the fewest
 * is the one that decides how long the party can keep fighting.
 */
export function PaceTile({ tile }: PaceTileProps): React.JSX.Element {
  if (tile.rows.length === 0) {
    return (
      <TileShell id="pace" title="Pace">
        <Note>No cards seen yet</Note>
      </TileShell>
    )
  }
  const fewest = Math.min(...tile.rows.map((row) => row.turnsLeft))
  // Singling someone out needs a difference: with one character, or all tied, nobody is "lowest".
  const singleOut = tile.rows.some((row) => row.turnsLeft > fewest)
  const anyReturning = tile.rows.some((row) => returning(row) > 0)
  const anyPending = tile.rows.some((row) => row.activeLost > 0)
  const anyRecovery = tile.rows.some((row) => row.recovery !== null)

  return (
    <TileShell id="pace" title="Pace">
      <table className="t-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th scope="col" className="t-col-bar" title="Cards in hand, discard and lost">
              Cards
            </th>
            <th scope="col" title="Turns left: the most the cards can still pay for">
              Turns
            </th>
            <th scope="col" title="Turns one more lost card would take away">
              Per lost
            </th>
            <th scope="col" title="Damage negated by losing cards">
              Negated
            </th>
            <th scope="col" title="Experience earned, and per round">
              XP
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.rows.map((row) => {
            const lowest = singleOut && row.turnsLeft === fewest
            return (
              <tr key={row.id}>
                <th scope="row" className="t-name">
                  {row.name}
                  {row.longResting && <span className="t-tag">long rest</span>}
                </th>
                <td className="t-col-bar">
                  <span className="t-piles">
                    <span className="t-pile--hand">
                      <span className="t-sr">Hand </span>
                      {row.hand}
                    </span>
                    <span className="t-pile--discard">
                      <span className="t-sr">Discard </span>
                      {row.discard}
                    </span>
                    {returning(row) > 0 && (
                      <span className="t-pile--active">
                        <span className="t-sr">On board </span>
                        {returning(row)}
                      </span>
                    )}
                    <span className="t-pile--lost">
                      <span className="t-sr">Lost </span>
                      {row.lost}
                      {row.activeLost > 0 && (
                        <span className="t-pending">
                          +{row.activeLost}
                          <span className="t-sr"> lost when the active cards end</span>
                        </span>
                      )}
                    </span>
                  </span>
                  <CardStrip row={row} />
                </td>
                <td className="t-num">
                  <span className={lowest ? 't-big t-turns t-lowest' : 't-big t-turns'}>
                    {row.turnsLeft}
                  </span>
                  {lowest && <span className="t-sr">fewest turns left</span>}
                  {row.activeBack > 0 && (
                    <span className="t-sub t-back">+{row.activeBack} when back</span>
                  )}
                  {row.activeBurnt > 0 && (
                    <span className="t-sub t-burnt">−{row.activeBurnt} burnt</span>
                  )}
                  {row.recovery !== null && (
                    <span className="t-sub t-recover">
                      {row.recovery.turns} with {row.recovery.card}
                    </span>
                  )}
                </td>
                <td className="t-num t-muted">−{row.lostCardCost}</td>
                <td className="t-num t-negated">{row.damageNegated}</td>
                <td className="t-num">
                  <span className="t-xp">{row.xp}</span>
                  {row.xpPerRound !== null && (
                    <span className="t-sub">{oneDecimal(row.xpPerRound)} a round</span>
                  )}
                </td>
              </tr>
            )
          })}
        </tbody>
      </table>
      <p className="t-foot t-muted">
        Turns: the most the cards can still pay for. Per lost: what one more lost card costs.
        Negated: damage avoided by losing cards. On board: persistent cards still in play, back in
        the discard pile when they end. +n: persistent cards that will be lost when they end. When
        back: the turns you gain when the on-board cards return. Burnt: the turns the +n cards cost;
        Turns already leaves them out.
        {anyRecovery &&
          ' With a card: the turns the cards pay for if it is played to bring the lost cards back.'}
      </p>
      <p className="t-legend">
        <span className="t-pile--hand">Hand</span>
        <span className="t-pile--discard">Discard</span>
        {anyReturning && <span className="t-pile--active">On board, back when it ends</span>}
        <span className="t-pile--lost">Lost</span>
        {anyPending && <span className="t-pending">+n on board, lost when it ends</span>}
      </p>
    </TileShell>
  )
}
