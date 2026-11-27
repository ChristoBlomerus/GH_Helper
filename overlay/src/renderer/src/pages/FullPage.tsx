import type { AppStatus } from '../../../shared/appStatus'
import type { AskView } from '../../../shared/ask'
import type { TileId } from '../../../shared/layout'
import type { StateMessage } from '../../../shared/protocol'
import { TILE_SPECS } from '../layout/layout'
import { AskTile } from '../tiles/AskTile'
import { CardsFull } from '../tiles/CardsFull'
import { TileContent } from '../tiles/TileContent'
import './pages.css'

interface FullPageProps {
  id: TileId
  state: StateMessage | null
  status: AppStatus | null
  quiet: boolean
  ask: AskView
}

/**
 * A tile's full view, beside the toolbar: the tile's own detailed version where it has one (Cards, and What next? with the steps of
 * every play), otherwise the tile itself with the screen to grow into. It updates live like the tiles, and it is see-through, so the
 * board shows behind it.
 */
export function FullPage({ id, state, status, quiet, ask }: FullPageProps): React.JSX.Element {
  return (
    <section
      className="full-page"
      aria-label={`${TILE_SPECS[id].title}, full view`}
      data-testid={`full-${id}`}
    >
      <div className="full-page__content">
        {id === 'cards' && state !== null ? (
          <CardsFull tile={state.tiles.cards} />
        ) : id === 'ask' ? (
          <AskTile view={ask} scenario={state?.scenario ?? null} full />
        ) : (
          <TileContent id={id} state={state} status={status} quiet={quiet} ask={ask} />
        )}
      </div>
    </section>
  )
}
