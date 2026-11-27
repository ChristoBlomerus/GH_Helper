import { EditBar } from './edit/EditBar'
import { useAskView } from './hooks/useAskView'
import { useAppStatus, useHostState } from './hooks/useHostData'
import { useJournalQuiet } from './hooks/useJournalQuiet'
import { useOverlayMode } from './hooks/useOverlayMode'
import { useLostPressRecovery } from './input/lostPress'
import { TILE_SPECS, hiddenTileIds, visibleTiles } from './layout/layout'
import { useLayout } from './layout/useLayout'
import { FullPage } from './pages/FullPage'
import { Toolbar } from './pages/Toolbar'
import { usePage } from './pages/usePage'
import { TileContent } from './tiles/TileContent'
import { TileFrame } from './tiles/TileFrame'

function App(): React.JSX.Element {
  const mode = useOverlayMode()
  const state = useHostState()
  const status = useAppStatus()
  // Held here, not in the Ask tile: Home and a full view are different pages, so the tile is unmounted and mounted again between them.
  const ask = useAskView()
  const quiet = useJournalQuiet(status)
  const { page, select, showHome } = usePage(ask)
  const layout = useLayout(showHome)
  const editing = mode === 'edit'
  // The overlay takes the mouse only while editing; Windows may drop a click's button-down then (input/lostPress.ts).
  useLostPressRecovery(editing)

  return (
    <main className={`overlay overlay--${mode}`}>
      {page === 'home' &&
        layout.layout !== null &&
        visibleTiles(layout.layout).map((rect) => (
          <TileFrame
            key={rect.id}
            spec={TILE_SPECS[rect.id]}
            rect={rect}
            editable={editing}
            onChange={(next) => layout.moveTile(rect.id, next)}
            onHide={() => layout.hideTile(rect.id)}
          >
            <TileContent id={rect.id} state={state} status={status} quiet={quiet} ask={ask} />
          </TileFrame>
        ))}
      {editing && page === 'home' && layout.layout !== null && (
        <EditBar
          hidden={hiddenTileIds(layout.layout)}
          canUndoReset={layout.canUndoReset}
          onShow={layout.showTile}
          onReset={layout.reset}
          onUndoReset={layout.undoReset}
        />
      )}
      {page !== 'home' && (
        <FullPage id={page} state={state} status={status} quiet={quiet} ask={ask} />
      )}
      {editing && <Toolbar page={page} onSelect={select} />}
    </main>
  )
}

export default App
