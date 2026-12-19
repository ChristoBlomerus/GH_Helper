import { useMemo } from 'react'
import type { CatalogueMessage } from '../../../shared/protocol'
import { CatalogueContext, indexCatalogue } from './catalogue'

/** Makes the host's catalogue available to every tile below, so a play can be drawn as its cards without each tile being handed it. */
export function CatalogueProvider({
  catalogue,
  children
}: {
  catalogue: CatalogueMessage | null
  children: React.ReactNode
}): React.JSX.Element {
  const index = useMemo(() => indexCatalogue(catalogue), [catalogue])
  return <CatalogueContext.Provider value={index}>{children}</CatalogueContext.Provider>
}
