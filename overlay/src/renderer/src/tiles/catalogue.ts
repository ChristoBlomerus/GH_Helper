import { createContext, useContext } from 'react'
import type { CatalogueCard, CatalogueMessage } from '../../../shared/protocol'

/** Every card of the party's classes by its card id, which is how a play names a card. Ids are unique across classes. */
export type CatalogueIndex = ReadonlyMap<number, CatalogueCard>

const NO_CARDS: CatalogueIndex = new Map()

export const CatalogueContext = createContext<CatalogueIndex>(NO_CARDS)

/** The catalogue the host sent, by card id; empty before it has sent one. */
export function indexCatalogue(catalogue: CatalogueMessage | null): CatalogueIndex {
  if (catalogue === null) return NO_CARDS
  return new Map(catalogue.classes.flatMap((entry) => entry.cards.map((card) => [card.id, card])))
}

/** The cards a play may name, from the host's catalogue; a card not in it (or no catalogue yet) is simply not drawn. */
export function useCatalogueIndex(): CatalogueIndex {
  return useContext(CatalogueContext)
}
