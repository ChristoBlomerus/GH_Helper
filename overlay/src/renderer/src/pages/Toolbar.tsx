import {
  CARD_SHARING_LABELS,
  CARD_SHARING_MODES,
  type CardSharing,
  type CardSharingView
} from '../../../shared/cardSharing'
import { TILE_IDS, type TileId } from '../../../shared/layout'
import { TILE_SPECS } from '../layout/layout'
import './pages.css'

/** What the overlay shows while Shift+F9 is on: Home (the tiles, to move, add and remove) or one tile's full view. */
export type Page = 'home' | TileId

interface ToolbarProps {
  page: Page
  onSelect(page: Page): void
  /** Whose cards the plugin lists, from the tray's choice; null until main has said (then the group is not shown). */
  sharing?: CardSharingView | null
  onChooseSharing?(mode: CardSharing): void
}

const ENTRIES: readonly { page: Page; label: string }[] = [
  { page: 'home', label: 'Home' },
  ...TILE_IDS.map((id) => ({ page: id, label: TILE_SPECS[id].title }))
]

/**
 * The way between Home and each tile's full view, shown only while Shift+F9 is on (the overlay takes the mouse then). Every tile
 * has an entry, also one removed from Home, so its full view is always there.
 */
export function Toolbar({
  page,
  onSelect,
  sharing = null,
  onChooseSharing
}: ToolbarProps): React.JSX.Element {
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
      {sharing !== null && (
        <div className="toolbar__sharing" role="group" aria-label="Cards shared">
          <p className="toolbar__sharing-title">Cards shared</p>
          {CARD_SHARING_MODES.map((mode) => (
            <button
              key={mode}
              type="button"
              className="toolbar__button toolbar__button--choice"
              aria-pressed={sharing.mode === mode}
              disabled={!sharing.canChoose}
              onClick={() => onChooseSharing?.(mode)}
            >
              {CARD_SHARING_LABELS[mode]}
            </button>
          ))}
          {!sharing.canChoose && (
            <p className="toolbar__sharing-note">Needs the game plugin: install it first</p>
          )}
        </div>
      )}
      <p className="toolbar__hint">Shift+F9: back to the game</p>
    </nav>
  )
}
