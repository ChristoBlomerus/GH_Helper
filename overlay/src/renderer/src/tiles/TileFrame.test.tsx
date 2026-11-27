import { fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import { TILE_SPECS, type Rect } from '../layout/layout'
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
  onChange: Mock<(rect: Rect) => void>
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
    const body = screen.getByText('tile content').parentElement as HTMLElement
    body.scrollTop = 120

    rerender(frame(true))
    expect(body.scrollTop).toBe(120)

    rerender(frame(false))
    expect(body.scrollTop).toBe(0)
  })
})
