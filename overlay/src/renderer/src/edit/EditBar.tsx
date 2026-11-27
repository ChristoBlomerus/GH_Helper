import { TILE_IDS, type TileId } from '../../../shared/layout'
import { useInputCounters } from '../hooks/useInputCounters'
import { TILE_SPECS } from '../layout/layout'
import './editBar.css'

interface EditBarProps {
  /** The tiles that are hidden, offered here to be added back. */
  hidden: readonly TileId[]
  canUndoReset: boolean
  onShow(id: TileId): void
  onReset(): void
  onUndoReset(): void
}

/** Shown only in edit mode: how to use it, the hidden tiles to add back, and reset (with a short undo). */
export function EditBar({
  hidden,
  canUndoReset,
  onShow,
  onReset,
  onUndoReset
}: EditBarProps): React.JSX.Element {
  const input = useInputCounters()
  // In the tiles' own order, whatever order they were hidden in.
  const hiddenInOrder = TILE_IDS.filter((id) => hidden.includes(id))

  return (
    <aside className="edit-bar" aria-label="Edit layout">
      <p className="edit-bar__hint">
        Home: drag a tile by its title bar, resize it from its corner; ✕ removes it.
      </p>
      <div className="edit-bar__row">
        <div className="edit-bar__palette" role="group" aria-label="Hidden tiles">
          {hiddenInOrder.length === 0 ? (
            <span className="edit-bar__none">All tiles are shown</span>
          ) : (
            hiddenInOrder.map((id) => (
              <button
                key={id}
                type="button"
                className="edit-bar__button"
                aria-label={`Show ${TILE_SPECS[id].title}`}
                onClick={() => onShow(id)}
              >
                ＋ {TILE_SPECS[id].title}
              </button>
            ))
          )}
        </div>
        <button type="button" className="edit-bar__button" onClick={onReset}>
          Reset layout
        </button>
        {canUndoReset && (
          <button
            type="button"
            className="edit-bar__button edit-bar__button--undo"
            onClick={onUndoReset}
          >
            Undo reset
          </button>
        )}
      </div>
      <p className="edit-bar__diagnostic" data-testid="input-counters">
        pointer: down {input.down} · move {input.move} · up {input.up} · cancel {input.cancel} ·
        recovered {input.recovered}
      </p>
    </aside>
  )
}
