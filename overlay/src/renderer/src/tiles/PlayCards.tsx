import type { PlayCard, PlayLead } from '../../../shared/protocol'
import './ask.css'
import { CardFace, type CardFaceSize } from './CardFace'
import { useCatalogueIndex } from './catalogue'

interface PlayCardsProps {
  cards: readonly PlayCard[]
  lead: PlayLead | null
  size: CardFaceSize
}

/**
 * The cards a play uses, drawn from the host's catalogue (docs/phase-4-plan.md §4e): each with the half to play outlined and numbered, the
 * other half dimmed, and the lead's initiative circled. A card the catalogue does not have (it has not arrived yet) is left out; the
 * title and steps still name it. Drawn by What next? and by the Review tile (§4f).
 */
export function PlayCards({ cards, lead, size }: PlayCardsProps): React.JSX.Element | null {
  const catalogue = useCatalogueIndex()
  const drawn = cards.flatMap((play) => {
    const card = catalogue.get(play.cardId)
    return card === undefined ? [] : [{ card, play }]
  })
  if (drawn.length === 0) return null
  return (
    <div className="ask-cards" data-testid="ask-cards">
      {drawn.map(({ card, play }) => (
        <CardFace
          key={`${card.id}-${play.order}`}
          card={card}
          play={play}
          lead={lead?.cardId === card.id}
          size={size}
        />
      ))}
    </div>
  )
}
