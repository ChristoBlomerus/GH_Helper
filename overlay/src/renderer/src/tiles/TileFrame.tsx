import { useEffect, useRef, type ReactNode } from 'react'
import { Rnd } from 'react-rnd'
import { SNAP, type Rect, type TileSpec } from '../layout/layout'
import './tileFrame.css'

interface TileFrameProps {
  spec: TileSpec
  rect: Rect
  /** True in edit mode: a header to drag by, a close button and a resize corner. In view mode the frame is plain and ignores the mouse. */
  editable: boolean
  /** The tile was moved or resized (called when the mouse is released, not during the drag). */
  onChange(rect: Rect): void
  onHide(): void
  children: ReactNode
}

/** Holds one tile at its place. While dragging, react-rnd moves it with a CSS transform; the layout changes only on release. */
export function TileFrame({
  spec,
  rect,
  editable,
  onChange,
  onHide,
  children
}: TileFrameProps): React.JSX.Element {
  const bodyRef = useRef<HTMLDivElement>(null)

  // The body scrolls in edit mode only (view mode has no mouse), so a tile left scrolled would hide its top with no way back.
  useEffect(() => {
    if (!editable && bodyRef.current) bodyRef.current.scrollTop = 0
  }, [editable])

  return (
    <Rnd
      position={{ x: rect.x, y: rect.y }}
      size={{ width: rect.w, height: rect.h }}
      minWidth={spec.minWidth}
      minHeight={spec.minHeight}
      dragGrid={[SNAP, SNAP]}
      resizeGrid={[SNAP, SNAP]}
      dragHandleClassName="tile-frame__handle"
      cancel=".tile-frame__close"
      disableDragging={!editable}
      enableResizing={editable ? { bottomRight: true } : false}
      resizeHandleComponent={
        editable
          ? {
              bottomRight: (
                <span className="tile-frame__corner" data-testid={`frame-${spec.id}-corner`} />
              )
            }
          : undefined
      }
      onDragStop={(_event, data) => {
        if (data.x !== rect.x || data.y !== rect.y) onChange({ ...rect, x: data.x, y: data.y })
      }}
      onResizeStop={(_event, _direction, element, _delta, position) => {
        const next = {
          x: position.x,
          y: position.y,
          w: element.offsetWidth,
          h: element.offsetHeight
        }
        // A click on the corner without moving also ends a "resize": that must not count as a change (it would save, and
        // take away the undo of a reset).
        if (next.x !== rect.x || next.y !== rect.y || next.w !== rect.w || next.h !== rect.h) {
          onChange(next)
        }
      }}
      className={editable ? 'tile-frame tile-frame--editable' : 'tile-frame'}
    >
      <section
        className="tile-frame__panel"
        data-testid={`frame-${spec.id}`}
        aria-label={spec.title}
      >
        {editable && (
          <header className="tile-frame__handle" data-testid={`frame-${spec.id}-handle`}>
            <span>{spec.title}</span>
            <button
              type="button"
              className="tile-frame__close"
              aria-label={`Hide ${spec.title}`}
              onClick={onHide}
            >
              ✕
            </button>
          </header>
        )}
        <div className="tile-frame__body" ref={bodyRef}>
          {children}
        </div>
      </section>
    </Rnd>
  )
}
