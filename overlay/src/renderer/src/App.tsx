import { EditBar } from './edit/EditBar'
import { useAskView } from './hooks/useAskView'
import { useAppStatus, useCardSharing, useCatalogue, useHostState } from './hooks/useHostData'
import { useJournalQuiet } from './hooks/useJournalQuiet'
import { useOverlayMode } from './hooks/useOverlayMode'
import { useLostPressRecovery } from './input/lostPress'
import { useMemo } from 'react'
import { TILE_SPECS, effectiveLayout, hiddenTileIds, visibleTiles } from './layout/layout'
import { useLayout } from './layout/useLayout'
import { useTileHeights } from './layout/useTileHeights'
import { EmptyHome } from './pages/EmptyHome'
import { FullPage } from './pages/FullPage'
import { Toolbar } from './pages/Toolbar'
import { usePage } from './pages/usePage'
import { CatalogueProvider } from './tiles/CatalogueProvider'
import { TileContent } from './tiles/TileContent'
import { TileFrame } from './tiles/TileFrame'

function App(): React.JSX.Element {
  const mode = useOverlayMode()
  const state = useHostState()
  const status = useAppStatus()
  // The party's cards, which a play names by id and the Ask tile draws (docs/phase-4-plan.md §4e).
  const catalogue = useCatalogue()
  // The toolbar's copy of the tray's "Cards shared" choice (§4c C8).
  const sharing = useCardSharing()
  // Held here, not in the Ask tile: Home and a full view are different pages, so the tile is unmounted and mounted again between them.
  const ask = useAskView()
  const quiet = useJournalQuiet(status)
  const { page, select, showHome } = usePage(ask)
  const layout = useLayout(showHome)
  const tileHeights = useTileHeights()
  // Each tile is as tall as what it shows, and the tiles the user has not placed flow in the columns around those heights.
  const shown = useMemo(
    () =>
      layout.layout !== null && layout.display !== null
        ? effectiveLayout(layout.layout, tileHeights.heights, layout.display)
        : null,
    [layout.layout, layout.display, tileHeights.heights]
  )
  const editing = mode === 'edit'
  // In the game with nothing on Home, say so: the overlay is up, but the mouse passes through and there is nothing to see.
  const homeIsEmpty = shown !== null && visibleTiles(shown).length === 0
  // The overlay takes the mouse only while editing; Windows may drop a click's button-down then (input/lostPress.ts).
  useLostPressRecovery(editing)

  return (
    <CatalogueProvider catalogue={catalogue}>
      <main className={`overlay overlay--${mode}`}>
        {page === 'home' &&
          shown !== null &&
          visibleTiles(shown).map((rect) => (
            <TileFrame
              key={rect.id}
              spec={TILE_SPECS[rect.id]}
              rect={rect}
              editable={editing}
              onChange={(next, patch) => layout.moveTile(rect.id, next, patch)}
              onHide={() => layout.hideTile(rect.id)}
              onMeasure={(height) => tileHeights.report(rect.id, height)}
              onFit={() => layout.fitTile(rect.id)}
              onInteraction={tileHeights.hold}
            >
              <TileContent id={rect.id} state={state} status={status} quiet={quiet} ask={ask} />
            </TileFrame>
          ))}
        {mode === 'view' && page === 'home' && homeIsEmpty && <EmptyHome />}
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
        {editing && (
          <Toolbar
            page={page}
            onSelect={select}
            sharing={sharing}
            onChooseSharing={(mode) => void window.ghcoach?.setCardSharing(mode)}
          />
        )}
      </main>
    </CatalogueProvider>
  )
}

export default App
