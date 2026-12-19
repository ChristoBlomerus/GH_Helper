import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import { TILE_SPECS, type Rect, type TilePatch } from '../layout/layout'
import { TileFrame } from './TileFrame'

const SPEC = TILE_SPECS.damage
const RECT = { x: 400, y: 200, w: 360, h: 216 }

/**
 * jsdom has no layout: every getBoundingClientRect is all zeros. react-rnd measures how far its element sits from its parent
 * (to work out the offset of its own CSS transform), so with zeros it would count the transform twice. A browser reports the
 * element where its transform puts it, so the stub does the same.
 */
function rectFromTransform(this: HTMLElement): DOMRect {
  const match = /translate\((-?[\d.]+)px,\s*(-?[\d.]+)px\)/.exec(this.style.transform)
  const left = match ? Number(match[1]) : 0
  const top = match ? Number(match[2]) : 0
  return new DOMRect(left, top, this.offsetWidth, this.offsetHeight)
}

/** jsdom also reports every element as 0 wide and 0 high; a browser reports the size the element was given. */
function sizeFromStyle(this: HTMLElement, property: 'width' | 'height'): number {
  return Number.parseFloat(this.style[property]) || 0
}

beforeEach(() => {
  vi.spyOn(HTMLElement.prototype, 'getBoundingClientRect').mockImplementation(rectFromTransform)
  vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockImplementation(function (
    this: HTMLElement
  ) {
    return sizeFromStyle.call(this, 'width')
  })
  vi.spyOn(HTMLElement.prototype, 'offsetHeight', 'get').mockImplementation(function (
    this: HTMLElement
  ) {
    return sizeFromStyle.call(this, 'height')
  })
})
afterEach(() => {
  vi.restoreAllMocks()
})

interface RenderedFrame {
  onChange: Mock<(rect: Rect, patch: TilePatch) => void>
  onHide: Mock<() => void>
  wrapper: HTMLElement
}

function renderFrame(editable: boolean): RenderedFrame {
  const onChange = vi.fn()
  const onHide = vi.fn()
  render(
    <TileFrame spec={SPEC} rect={RECT} editable={editable} onChange={onChange} onHide={onHide}>
      <p>tile content</p>
    </TileFrame>
  )
  const wrapper = screen.getByTestId('frame-damage').parentElement as HTMLElement
  return { onChange, onHide, wrapper }
}

function drag(handle: Element, by: { x: number; y: number }): void {
  fireEvent.mouseDown(handle, { clientX: 100, clientY: 100 })
  fireEvent.mouseMove(document, { clientX: 100 + by.x, clientY: 100 + by.y })
  // The release carries coordinates too; react-draggable reads the final position from it.
  fireEvent.mouseUp(document, { clientX: 100 + by.x, clientY: 100 + by.y })
}

describe('in view mode', () => {
  it('shows the content at its place and size, with no header, close button or resize corner', () => {
    const { wrapper } = renderFrame(false)

    expect(screen.getByText('tile content')).toBeInTheDocument()
    expect(wrapper.style.transform).toBe('translate(400px, 200px)')
    expect(wrapper.style.width).toBe('360px')
    expect(wrapper.style.height).toBe('216px')
    expect(screen.queryByRole('button')).not.toBeInTheDocument()
    expect(screen.queryByTestId('frame-damage-corner')).not.toBeInTheDocument()
    expect(screen.queryByTestId('frame-damage-handle')).not.toBeInTheDocument()
  })

  it('cannot be dragged', () => {
    const { wrapper, onChange } = renderFrame(false)

    drag(wrapper, { x: 80, y: 40 })

    expect(onChange).not.toHaveBeenCalled()
    expect(wrapper.style.transform).toBe('translate(400px, 200px)')
  })
})

describe('in edit mode', () => {
  it('has a drag header with the title, a close button and a resize corner', () => {
    renderFrame(true)

    expect(screen.getByTestId('frame-damage-handle')).toHaveTextContent('Damage')
    expect(screen.getByRole('button', { name: 'Hide Damage' })).toBeInTheDocument()
    expect(screen.getByTestId('frame-damage-corner')).toBeInTheDocument()
  })

  it('reports the new place, in whole 8 px steps, when the header is dragged', () => {
    const { onChange } = renderFrame(true)

    drag(screen.getByTestId('frame-damage-handle'), { x: 83, y: 45 })

    expect(onChange).toHaveBeenCalledTimes(1)
    const rect = onChange.mock.calls[0][0] as typeof RECT
    expect(rect.x).toBeGreaterThan(RECT.x)
    expect(rect.y).toBeGreaterThan(RECT.y)
    expect(rect.x % 8).toBe(0)
    expect(rect.y % 8).toBe(0)
    expect(rect.w).toBe(RECT.w)
    expect(rect.h).toBe(RECT.h)
  })

  it('does not report a change when the header is only clicked', () => {
    const { onChange } = renderFrame(true)

    drag(screen.getByTestId('frame-damage-handle'), { x: 0, y: 0 })

    expect(onChange).not.toHaveBeenCalled()
  })

  it('does not report a change when the resize corner is only clicked', () => {
    const { onChange } = renderFrame(true)
    const corner = screen.getByTestId('frame-damage-corner')

    fireEvent.mouseDown(corner, { clientX: 100, clientY: 100 })
    fireEvent.mouseUp(document, { clientX: 100, clientY: 100 })

    expect(onChange).not.toHaveBeenCalled()
  })

  it('hides the tile from the close button, without starting a drag', () => {
    const { onHide, onChange } = renderFrame(true)
    const close = screen.getByRole('button', { name: 'Hide Damage' })

    fireEvent.mouseDown(close, { clientX: 100, clientY: 100 })
    fireEvent.mouseMove(document, { clientX: 140, clientY: 140 })
    fireEvent.mouseUp(document)
    fireEvent.click(close)

    expect(onHide).toHaveBeenCalledTimes(1)
    expect(onChange).not.toHaveBeenCalled()
  })

  it('puts a scrolled tile back at the top when edit mode ends, since view mode cannot scroll', () => {
    const frame = (editable: boolean): React.JSX.Element => (
      <TileFrame spec={SPEC} rect={RECT} editable={editable} onChange={vi.fn()} onHide={vi.fn()}>
        <p>tile content</p>
      </TileFrame>
    )
    const { rerender } = render(frame(true))
    const body = screen.getByText('tile content').closest('.tile-frame__body') as HTMLElement
    body.scrollTop = 120

    rerender(frame(true))
    expect(body.scrollTop).toBe(120)

    rerender(frame(false))
    expect(body.scrollTop).toBe(0)
  })

  it('says when a drag starts and ends, so the tiles do not flow under the mouse', () => {
    const onInteraction = vi.fn()
    render(
      <TileFrame
        spec={SPEC}
        rect={RECT}
        editable
        onChange={vi.fn()}
        onHide={vi.fn()}
        onInteraction={onInteraction}
      >
        <p>tile content</p>
      </TileFrame>
    )

    drag(screen.getByTestId('frame-damage-handle'), { x: 83, y: 45 })

    expect(onInteraction.mock.calls.map((call) => call[0])).toEqual([true, false])
  })

  it('says a drag made the tile the users to place', () => {
    const { onChange } = renderFrame(true)

    drag(screen.getByTestId('frame-damage-handle'), { x: 83, y: 45 })

    expect(onChange.mock.calls[0][1]).toEqual({ placed: 'user' })
  })

  it('has a Fit button that asks for the tile to follow its content again, and none without a handler', () => {
    const onFit = vi.fn()
    const { rerender } = render(
      <TileFrame spec={SPEC} rect={RECT} editable onChange={vi.fn()} onHide={vi.fn()} onFit={onFit}>
        <p>tile content</p>
      </TileFrame>
    )

    fireEvent.click(screen.getByRole('button', { name: 'Fit Damage' }))
    expect(onFit).toHaveBeenCalledTimes(1)

    rerender(
      <TileFrame spec={SPEC} rect={RECT} editable onChange={vi.fn()} onHide={vi.fn()}>
        <p>tile content</p>
      </TileFrame>
    )
    expect(screen.queryByRole('button', { name: 'Fit Damage' })).not.toBeInTheDocument()
  })
})

/** What the page does with a content size that changes: jsdom has no ResizeObserver, so this one is told when to report. */
class FakeResizeObserver {
  static instances: FakeResizeObserver[] = []
  observe = vi.fn()
  disconnect = vi.fn()
  constructor(readonly callback: () => void) {
    FakeResizeObserver.instances.push(this)
  }
}

describe('a tile that follows its content', () => {
  beforeEach(() => {
    FakeResizeObserver.instances = []
    vi.stubGlobal('ResizeObserver', FakeResizeObserver)
  })
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  function renderMeasured(onMeasure: (height: number) => void): HTMLElement {
    render(
      <TileFrame
        spec={SPEC}
        rect={RECT}
        editable={false}
        onChange={vi.fn()}
        onHide={vi.fn()}
        onMeasure={onMeasure}
      >
        <p>tile content</p>
      </TileFrame>
    )
    return screen.getByTestId('frame-damage').parentElement as HTMLElement
  }

  function setSize(element: Element, sizes: Record<string, unknown>): void {
    for (const [name, value] of Object.entries(sizes)) {
      Object.defineProperty(element, name, { value, configurable: true })
    }
  }

  it('reports how tall it needs to be when its content changes size, on the grid and with the room for the title', () => {
    const onMeasure = vi.fn()
    renderMeasured(onMeasure)
    const content = screen.getByText('tile content').closest('.tile-frame__content') as HTMLElement
    setSize(content, { offsetHeight: 300 })

    FakeResizeObserver.instances[0].callback()

    expect(onMeasure).toHaveBeenCalledWith(368) // 300 of content, 22 of frame, 40 for the title, up to the next 8
  })

  it('leaves out the line its own title takes inside it, which edit mode shows in the frame instead', () => {
    const onMeasure = vi.fn()
    render(
      <TileFrame
        spec={SPEC}
        rect={RECT}
        editable={false}
        onChange={vi.fn()}
        onHide={vi.fn()}
        onMeasure={onMeasure}
      >
        <h2 className="t-title">Damage</h2>
        <p>tile content</p>
      </TileFrame>
    )
    const content = screen.getByText('tile content').closest('.tile-frame__content') as HTMLElement
    const title = screen.getByText('Damage')
    setSize(content, { offsetHeight: 300 })
    setSize(title, { offsetHeight: 18, offsetParent: document.body })
    title.style.marginBottom = '6px' // the page's stylesheet says so; jsdom has not loaded it

    FakeResizeObserver.instances[0].callback()

    expect(onMeasure).toHaveBeenCalledWith(tileHeightForTest(300 - 18 - 6))
  })

  it('shows a fade when its content is taller than the tile, and not otherwise', () => {
    const wrapper = renderMeasured(vi.fn())
    const body = screen.getByText('tile content').closest('.tile-frame__body') as HTMLElement

    setSize(body, { scrollHeight: 500, clientHeight: 300 })
    act(() => FakeResizeObserver.instances[0].callback())
    expect(wrapper).toHaveClass('tile-frame--more')

    setSize(body, { scrollHeight: 300, clientHeight: 300 })
    act(() => FakeResizeObserver.instances[0].callback())
    expect(wrapper).not.toHaveClass('tile-frame--more')
  })

  it('stops watching when it goes away', () => {
    const { unmount } = render(
      <TileFrame spec={SPEC} rect={RECT} editable={false} onChange={vi.fn()} onHide={vi.fn()}>
        <p>tile content</p>
      </TileFrame>
    )

    unmount()

    expect(FakeResizeObserver.instances[0].disconnect).toHaveBeenCalled()
  })
})

/** The height the page gives a tile for this much content (the same sum the layout makes). */
function tileHeightForTest(content: number): number {
  return Math.ceil((content + 22 + 40) / 8) * 8
}
