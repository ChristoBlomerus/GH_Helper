import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES } from './availability'
import {
  effectName,
  halfParts,
  lossText,
  type CardRow,
  type CharacterCards,
  type Half
} from './cardPicks'
import { Note, SharingNote, TileShell } from './parts'
import { ALL_HANDS_NOTE, hiddenCardsText, type Sharing } from './sharingText'

interface CardsFullProps {
  tile: TileSet['cards']
  /** Whose cards the plugin listed (the scenario's `sharing`): the page says so when all hands are shared. */
  sharing?: Sharing
}

function HalfCell({ half }: { half: Half }): React.JSX.Element {
  const parts = halfParts(half)
  const loss = lossText(half)
  return (
    <td>
      {parts.length === 0 ? <span className="t-muted">—</span> : <span>{parts.join(' · ')}</span>}
      {half.unpriced.length > 0 && (
        <span className="t-sub">also: {half.unpriced.map(effectName).join(', ')}</span>
      )}
      {loss !== null && <span className="t-sub t-blood">{loss}</span>}
    </td>
  )
}

/** What a card in a pile that is not the hand is tagged with; the hand's cards, which are the usual ones, carry none. */
const PILE_TAGS: Record<CardRow['pile'], string | null> = {
  round: 'this round',
  hand: null,
  discard: 'discard',
  board: 'on the board',
  lost: 'lost'
}

function DeckNote({ character }: { character: CharacterCards }): React.JSX.Element {
  const unknown = character.unknownCards
  return (
    <p className="t-foot t-muted">
      {character.deckKnown
        ? 'Damage: the average to one target from the modifier cards left in this deck; perks, items and the board are not counted.'
        : 'Damage: the printed number, because this deck is not known.'}
      {unknown > 0 &&
        ` ${unknown} ${unknown === 1 ? 'card is' : 'cards are'} not in the rules data, so not shown.`}
    </p>
  )
}

function Character({
  character,
  sharing
}: {
  character: CharacterCards
  sharing: Sharing
}): React.JSX.Element {
  const headingId = `cards-full-${character.id}`
  return (
    <section className="cards-full__character" aria-labelledby={headingId}>
      <h3 id={headingId} className="cards-full__name">
        {character.name}
        {!character.yours && <span className="t-tag">ally</span>}
      </h3>
      {character.hidden ? (
        <Note>{hiddenCardsText(sharing)}.</Note>
      ) : character.cards.length === 0 ? (
        <Note>No cards in hand.</Note>
      ) : (
        <>
          <table className="t-table cards-full__table">
            <thead>
              <tr>
                <th scope="col">Card</th>
                <th scope="col" className="t-num">
                  Initiative
                </th>
                <th scope="col">Top</th>
                <th scope="col">Bottom</th>
              </tr>
            </thead>
            <tbody>
              {character.cards.map((card) => (
                <tr key={`${card.pile}-${card.id}`}>
                  <th scope="row">
                    {card.name}
                    {PILE_TAGS[card.pile] !== null && (
                      <span className="t-tag">{PILE_TAGS[card.pile]}</span>
                    )}
                  </th>
                  <td className="t-num">{card.initiative}</td>
                  <HalfCell half={card.top} />
                  <HalfCell half={card.bottom} />
                </tr>
              ))}
            </tbody>
          </table>
          <DeckNote character={character} />
        </>
      )}
    </section>
  )
}

/**
 * The Cards tile's full view: every card each character has, wherever it is (this round, hand, discard, on the board, lost), both
 * halves, with what losing the card costs.
 */
export function CardsFull({ tile, sharing }: CardsFullProps): React.JSX.Element {
  const unavailable = UNAVAILABLE_NOTES.get(tile.availability)
  return (
    <TileShell id="cards" title="Cards">
      {unavailable !== undefined ? (
        <Note tone={unavailable.tone}>{unavailable.text}</Note>
      ) : tile.characters.length === 0 ? (
        <Note>No characters yet</Note>
      ) : (
        tile.characters.map((character) => (
          <Character key={character.id} character={character} sharing={sharing} />
        ))
      )}
      <SharingNote sharing={sharing} text={ALL_HANDS_NOTE} />
    </TileShell>
  )
}
