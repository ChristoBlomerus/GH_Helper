import { useId } from 'react'
import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES as UNAVAILABLE } from './availability'
import { humanizePhase, oneDecimal, percent } from './format'
import { Note, SharingNote, TileShell } from './parts'
import { ALL_HANDS_NOTE, hiddenDeckText, type Sharing } from './sharingText'

interface DeckTileProps {
  tile: TileSet['deck']
  /** Whose cards the plugin listed (the scenario's `sharing`): the tile says so when all hands are shared. */
  sharing?: Sharing
}

type DeckRow = TileSet['deck']['rows'][number]
type Point = DeckRow['odds'][number]['normal']

const BASE_ATTACK = 3
const both = (point: Point): string =>
  `${oneDecimal(point.average)} / ${percent(point.chanceOfZero)}`

/** The odds of one character's modifier deck at a base 3 attack, and (when the tile is tall enough) at every base from 1 to 6. */
function Odds({ row, showAll }: { row: DeckRow; showAll: boolean }): React.JSX.Element {
  const base = row.odds.find((odds) => odds.baseAttack === BASE_ATTACK)
  if (row.odds.length === 0 || base === undefined) return <Note>No odds yet</Note>
  return (
    <>
      <table className="t-odds" aria-label={`${row.name}: a base ${BASE_ATTACK} attack`}>
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Measure</span>
            </th>
            <th scope="col">Plain</th>
            <th scope="col">Advantage</th>
            <th scope="col">Disadvantage</th>
          </tr>
        </thead>
        <tbody>
          <tr>
            <th scope="row">Average</th>
            <td className="t-num t-amber">{oneDecimal(base.normal.average)}</td>
            <td className="t-num">{oneDecimal(base.advantage.average)}</td>
            <td className="t-num">{oneDecimal(base.disadvantage.average)}</td>
          </tr>
          <tr>
            <th scope="row">Chance of 0</th>
            <td className="t-num">{percent(base.normal.chanceOfZero)}</td>
            <td className="t-num">{percent(base.advantage.chanceOfZero)}</td>
            <td className="t-num">{percent(base.disadvantage.chanceOfZero)}</td>
          </tr>
        </tbody>
      </table>
      {showAll && (
        <div className="t-odds--all">
          <table className="t-odds" aria-label={`${row.name}: base attacks 1 to 6`}>
            <thead>
              <tr>
                <th scope="col">Base</th>
                <th scope="col">Plain</th>
                <th scope="col">Advantage</th>
                <th scope="col">Disadvantage</th>
              </tr>
            </thead>
            <tbody>
              {row.odds.map((odds) => (
                <tr key={odds.baseAttack}>
                  <th scope="row">{odds.baseAttack}</th>
                  <td className="t-num">{both(odds.normal)}</td>
                  <td className="t-num">{both(odds.advantage)}</td>
                  <td className="t-num">{both(odds.disadvantage)}</td>
                </tr>
              ))}
            </tbody>
          </table>
          <p className="t-sub">Average / chance of 0</p>
        </div>
      )}
    </>
  )
}

function DeckSection({
  row,
  showAll,
  sharing
}: {
  row: DeckRow
  showAll: boolean
  sharing: Sharing
}): React.JSX.Element {
  const unknown = row.unknownCards
  const headingId = useId()
  return (
    <section className="t-deck" aria-labelledby={headingId}>
      <header className="t-deck__head">
        <h3 className="t-name" id={headingId}>
          {row.name}
          {!row.yours && <span className="t-tag">ally</span>}
        </h3>
        {row.shufflePending && <span className="t-badge">Shuffle next</span>}
      </header>
      {row.hidden ? (
        <Note>{hiddenDeckText(sharing)}</Note>
      ) : (
        <>
          <p className="t-deck__stats">
            <span>{row.cardsLeft} cards left</span>
            <span className={row.doubleLeft === 0 ? 't-muted' : undefined}>
              ×2 {row.doubleLeft}
            </span>
            <span className={row.nullLeft === 0 ? 't-muted' : undefined}>×0 {row.nullLeft}</span>
            <span className={row.bless === 0 ? 't-muted' : 't-moss'}>Bless {row.bless}</span>
            <span className={row.curse === 0 ? 't-muted' : 't-blood'}>Curse {row.curse}</span>
          </p>
          <Odds row={row} showAll={showAll} />
          {row.afterReshuffle && <p className="t-sub">Odds for after the reshuffle</p>}
          {unknown > 0 && (
            <p className="t-sub">
              {unknown} unknown {unknown === 1 ? 'card' : 'cards'} left out
            </p>
          )}
        </>
      )}
    </section>
  )
}

/**
 * The modifier decks: what is left in them and what an attack is worth. The odds are exact for the cards still in the deck, so a
 * character whose deck is thin in good cards shows it before the draw.
 */
export function DeckTile({ tile, sharing }: DeckTileProps): React.JSX.Element {
  if (tile.availability !== 'ok') {
    const known = UNAVAILABLE.get(tile.availability)
    return (
      <TileShell id="deck" title="Deck">
        <Note tone={known?.tone ?? 'quiet'}>
          {known?.text ?? `Deck odds are not available (${tile.availability})`}
        </Note>
      </TileShell>
    )
  }
  // The full base 1 to 6 table is tall: it is shown only when there is one deck to show it for, so it never pushes a second deck
  // out of a tile that cannot scroll.
  const showAll = tile.rows.filter((row) => !row.hidden).length === 1
  return (
    <TileShell id="deck" title="Deck">
      {tile.rows.length === 0 ? (
        <Note>No decks yet</Note>
      ) : (
        tile.rows.map((row) => (
          <DeckSection key={row.id} row={row} showAll={showAll} sharing={sharing} />
        ))
      )}
      {tile.asOfPhase !== null && (
        <p className="t-foot t-muted">As of {humanizePhase(tile.asOfPhase)}</p>
      )}
      <SharingNote sharing={sharing} text={ALL_HANDS_NOTE} />
    </TileShell>
  )
}
