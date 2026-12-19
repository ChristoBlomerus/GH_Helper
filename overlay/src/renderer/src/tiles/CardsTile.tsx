import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES } from './availability'
import {
  bestAttack,
  bestSupport,
  halfParts,
  isPlayable,
  lossText,
  type CharacterCards,
  type Pick
} from './cardPicks'
import { oneDecimal } from './format'
import { Note, RowName, SharingNote, TileShell } from './parts'
import { ALL_HANDS_NOTE, allyDetail, hiddenCardsText, type Sharing } from './sharingText'

interface CardsTileProps {
  tile: TileSet['cards']
  /** Whose cards the plugin listed (the scenario's `sharing`): the tile says so when all hands are shared. */
  sharing?: Sharing
}

function Loss({ pick }: { pick: Pick }): React.JSX.Element | null {
  const loss = lossText(pick.half)
  return loss === null ? null : <span className="t-sub t-blood">{loss}</span>
}

function AttackCell({ character }: { character: CharacterCards }): React.JSX.Element {
  const pick = bestAttack(character.cards)
  if (pick === null) return <td className="t-muted">—</td>
  return (
    <td>
      <span className="t-big t-amber">{oneDecimal(pick.half.damage)}</span>
      <span className="t-sub">
        {pick.card.name}, {pick.side}
      </span>
      {!character.deckKnown && <span className="t-sub">printed number</span>}
      <Loss pick={pick} />
    </td>
  )
}

function SupportCell({ character }: { character: CharacterCards }): React.JSX.Element {
  const pick = bestSupport(character.cards)
  if (pick === null) return <td className="t-muted">—</td>
  const what = halfParts(pick.half).filter(
    (part) => part.startsWith('heal') || part.startsWith('shield')
  )
  return (
    <td>
      <span className="t-big t-moss">{oneDecimal(pick.half.heal + pick.half.shield)}</span>
      <span className="t-sub">
        {pick.card.name}, {pick.side}: {what.join(' · ')}
      </span>
      <Loss pick={pick} />
    </td>
  )
}

function CharacterRow({
  character,
  sharing
}: {
  character: CharacterCards
  sharing: Sharing
}): React.JSX.Element {
  const name = <RowName name={character.name} detail={allyDetail(character.yours)} />
  // The discard, the board and the lost pile are listed too (for the full view), but only what can still be played is picked from.
  if (character.hidden || !character.cards.some(isPlayable)) {
    return (
      <tr>
        {name}
        <td colSpan={2} className="t-muted">
          {character.hidden ? hiddenCardsText(sharing) : 'No cards in hand'}
        </td>
      </tr>
    )
  }
  return (
    <tr>
      {name}
      <AttackCell character={character} />
      <SupportCell character={character} />
    </tr>
  )
}

/**
 * Each character's strongest card halves right now: the best attack and the best heal or shield, with what losing the card costs.
 * The full view (Shift+F9, then Cards) lists every card with both halves.
 */
export function CardsTile({ tile, sharing }: CardsTileProps): React.JSX.Element {
  const unavailable = UNAVAILABLE_NOTES.get(tile.availability)
  if (unavailable !== undefined) {
    return (
      <TileShell id="cards" title="Cards">
        <Note tone={unavailable.tone}>{unavailable.text}</Note>
      </TileShell>
    )
  }
  if (tile.characters.length === 0) {
    return (
      <TileShell id="cards" title="Cards">
        <Note>No characters yet</Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="cards" title="Cards">
      <table className="t-table t-cards">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th scope="col" title="The half with the most expected damage to one target">
              Best attack
            </th>
            <th scope="col" title="The half with the most healing and shield together">
              Best heal or shield
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.characters.map((character) => (
            <CharacterRow key={character.id} character={character} sharing={sharing} />
          ))}
        </tbody>
      </table>
      <p className="t-foot t-muted">
        Damage is the average to one target from the modifier cards left; perks, items and the board
        are not counted. Every card, both halves: Shift+F9, then Cards.
      </p>
      <SharingNote sharing={sharing} text={ALL_HANDS_NOTE} />
    </TileShell>
  )
}
