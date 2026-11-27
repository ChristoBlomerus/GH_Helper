import { TILE_IDS, type TileId } from '../../../shared/layout'
import { TILE_SPECS } from '../layout/layout'
import './pages.css'

/** What the overlay shows while Shift+F9 is on: Home (the tiles, to move, add and remove) or one tile's full view. */
export type Page = 'home' | TileId

interface ToolbarProps {
  page: Page
  onSelect(page: Page): void
}

const ENTRIES: readonly { page: Page; label: string }[] = [
  { page: 'home', label: 'Home' },
  ...TILE_IDS.map((id) => ({ page: id, label: TILE_SPECS[id].title }))
]

/**
 * The way between Home and each tile's full view, shown only while Shift+F9 is on (the overlay takes the mouse then). Every tile
 * has an entry, also one removed from Home, so its full view is always there.
 */
export function Toolbar({ page, onSelect }: ToolbarProps): React.JSX.Element {
  return (
    <nav className="toolbar" aria-label="Overlay pages">
      <ul className="toolbar__list">
        {ENTRIES.map((entry) => (
          <li key={entry.page} className="toolbar__item">
            <button
              type="button"
              className="toolbar__button"
              aria-current={entry.page === page ? 'page' : undefined}
              onClick={() => onSelect(entry.page)}
            >
              {entry.label}
            </button>
          </li>
        ))}
      </ul>
      <p className="toolbar__hint">Shift+F9: back to the game</p>
    </nav>
  )
}
