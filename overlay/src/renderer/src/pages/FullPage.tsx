import type { AppStatus } from '../../../shared/appStatus'
import type { AskView } from '../../../shared/ask'
import type { TileId } from '../../../shared/layout'
import type { StateMessage } from '../../../shared/protocol'
import { TILE_SPECS } from '../layout/layout'
import { AskTile } from '../tiles/AskTile'
import { CardsFull } from '../tiles/CardsFull'
import { DamageTile } from '../tiles/DamageTile'
import { MomentsTile } from '../tiles/MomentsTile'
import { TeamTile } from '../tiles/TeamTile'
import { RecordsTile } from '../tiles/RecordsTile'
import { ReviewTile } from '../tiles/ReviewTile'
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
          <CardsFull tile={state.tiles.cards} sharing={state.scenario.sharing} />
        ) : id === 'ask' ? (
          <AskTile view={ask} scenario={state?.scenario ?? null} full />
        ) : id === 'review' && state !== null ? (
          <ReviewTile tile={state.tiles.review} full />
        ) : id === 'moments' && state !== null ? (
          <MomentsTile tile={state.tiles.moments} records={state.tiles.records} full />
        ) : id === 'records' && state !== null ? (
          <RecordsTile tile={state.tiles.records} full />
        ) : id === 'team' && state !== null ? (
          <TeamTile tile={state.tiles.team} full />
        ) : id === 'damage' && state !== null ? (
          <DamageTile
            tile={state.tiles.damage}
            resumedAtRound={state.scenario.resumedAtRound}
            records={state.tiles.records}
            full
          />
        ) : (
          <TileContent id={id} state={state} status={status} quiet={quiet} ask={ask} />
        )}
      </div>
    </section>
  )
}
