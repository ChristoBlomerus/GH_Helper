import { useEffect, useRef, useState, type ReactNode } from 'react'
import { Rnd } from 'react-rnd'
import { SNAP, tileHeightFor, type Rect, type TilePatch, type TileSpec } from '../layout/layout'
import './tileFrame.css'

interface TileFrameProps {
  spec: TileSpec
  rect: Rect
  /** True in edit mode: a header to drag by, a close button and a resize corner. In view mode the frame is plain and ignores the mouse. */
  editable: boolean
  /**
   * The tile was moved or resized (called when the mouse is released, not during the drag). `patch` says what that changed: a moved tile is
   * the user's to place, and a tile whose height was changed keeps the height it was given.
   */
  onChange(rect: Rect, patch: TilePatch): void
  onHide(): void
  /** The tile's content measured at this height, whole tile included (called when the content's size changes). */
  onMeasure?(height: number): void
  /** The Fit button: the tile follows its content again, at its default width, and flows with the others. */
  onFit?(): void
  /** A drag or a resize starts (true) or ends (false): the tiles must not flow again under the mouse in between. */
  onInteraction?(active: boolean): void
  children: ReactNode
}

/**
 * The room the tile's own title takes inside its content: a line and its margin in view mode, nothing in edit mode, where the frame's
 * title bar says it instead (the layout adds a fixed allowance for either).
 */
function titleBlock(content: HTMLElement): number {
  const title = content.querySelector<HTMLElement>('.t-title')
  if (title === null || title.offsetParent === null) return 0
  return title.offsetHeight + (Number.parseFloat(getComputedStyle(title).marginBottom) || 0)
}

/** Holds one tile at its place. While dragging, react-rnd moves it with a CSS transform; the layout changes only on release. */
export function TileFrame({
  spec,
  rect,
  editable,
  onChange,
  onHide,
  onMeasure,
  onFit,
  onInteraction,
  children
}: TileFrameProps): React.JSX.Element {
  const bodyRef = useRef<HTMLDivElement>(null)
  const contentRef = useRef<HTMLDivElement>(null)
  const measure = useRef(onMeasure)
  useEffect(() => {
    measure.current = onMeasure
  }, [onMeasure])
  // The content is taller than the tile: a fade at the bottom edge says there is more (docs/phase-4-plan.md §4b decision 2).
  const [more, setMore] = useState(false)

  // The body scrolls in edit mode only (view mode has no mouse), so a tile left scrolled would hide its top with no way back.
  useEffect(() => {
    if (!editable && bodyRef.current) bodyRef.current.scrollTop = 0
  }, [editable])

  // What the content measures at is what the tile's height follows. jsdom has no ResizeObserver, and nothing is measured there.
  useEffect(() => {
    const content = contentRef.current
    const body = bodyRef.current
    if (content === null || body === null || typeof ResizeObserver === 'undefined') return
    const observer = new ResizeObserver(() => {
      measure.current?.(tileHeightFor(content.offsetHeight - titleBlock(content)))
      setMore(body.scrollHeight > body.clientHeight + 1)
    })
    observer.observe(content)
    observer.observe(body)
    return () => observer.disconnect()
  }, [])

  const classes = ['tile-frame']
  if (editable) classes.push('tile-frame--editable')
  if (more) classes.push('tile-frame--more')

  return (
    <Rnd
      position={{ x: rect.x, y: rect.y }}
      size={{ width: rect.w, height: rect.h }}
      minWidth={spec.minWidth}
      minHeight={spec.minHeight}
      dragGrid={[SNAP, SNAP]}
      resizeGrid={[SNAP, SNAP]}
      dragHandleClassName="tile-frame__handle"
      cancel=".tile-frame__close,.tile-frame__fit"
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
      onDragStart={() => onInteraction?.(true)}
      onResizeStart={() => onInteraction?.(true)}
      onDragStop={(_event, data) => {
        onInteraction?.(false)
        if (data.x !== rect.x || data.y !== rect.y) {
          onChange({ ...rect, x: data.x, y: data.y }, { placed: 'user' })
        }
      }}
      onResizeStop={(_event, _direction, element, _delta, position) => {
        onInteraction?.(false)
        const next = {
          x: position.x,
          y: position.y,
          w: element.offsetWidth,
          h: element.offsetHeight
        }
        // A click on the corner without moving also ends a "resize": that must not count as a change (it would save, and
        // take away the undo of a reset).
        if (next.x !== rect.x || next.y !== rect.y || next.w !== rect.w || next.h !== rect.h) {
          const patch: TilePatch = {}
          if (next.h !== rect.h) patch.fit = 'fixed'
          if (next.x !== rect.x || next.y !== rect.y) patch.placed = 'user'
          onChange(next, patch)
        }
      }}
      className={classes.join(' ')}
    >
      <section
        className="tile-frame__panel"
        data-testid={`frame-${spec.id}`}
        aria-label={spec.title}
      >
        {editable && (
          <header className="tile-frame__handle" data-testid={`frame-${spec.id}-handle`}>
            <span>{spec.title}</span>
            <span className="tile-frame__buttons">
              {onFit !== undefined && (
                <button
                  type="button"
                  className="tile-frame__fit"
                  aria-label={`Fit ${spec.title}`}
                  title="Fit to its content"
                  onClick={onFit}
                >
                  Fit
                </button>
              )}
              <button
                type="button"
                className="tile-frame__close"
                aria-label={`Hide ${spec.title}`}
                onClick={onHide}
              >
                ✕
              </button>
            </span>
          </header>
        )}
        <div className="tile-frame__body" ref={bodyRef}>
          <div className="tile-frame__content" ref={contentRef}>
            {children}
          </div>
        </div>
      </section>
    </Rnd>
  )
}
