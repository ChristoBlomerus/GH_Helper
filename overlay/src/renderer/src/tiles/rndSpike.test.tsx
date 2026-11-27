import { fireEvent, render, screen } from '@testing-library/react'
import { Rnd } from 'react-rnd'
import { afterEach, beforeEach, expect, test, vi } from 'vitest'

// Decision D5 (docs/phase-1-plan.md): react-rnd is only used for tile placement if it runs on the pinned React
// without console warnings. This test is that check, and it stays as a guard when either package is upgraded.

const SNAP = 8

let consoleError: ReturnType<typeof vi.spyOn>
let consoleWarn: ReturnType<typeof vi.spyOn>

beforeEach(() => {
  consoleError = vi.spyOn(console, 'error').mockImplementation(() => {})
  consoleWarn = vi.spyOn(console, 'warn').mockImplementation(() => {})
})

afterEach(() => {
  vi.restoreAllMocks()
})

function renderTile(): HTMLElement {
  render(
    <Rnd
      default={{ x: 0, y: 0, width: 200, height: 100 }}
      dragGrid={[SNAP, SNAP]}
      resizeGrid={[SNAP, SNAP]}
      minWidth={96}
      minHeight={48}
    >
      <div data-testid="tile">tile</div>
    </Rnd>
  )
  return screen.getByTestId('tile').parentElement as HTMLElement
}

test('react-rnd renders on React 19 without console warnings or errors', () => {
  renderTile()

  expect(screen.getByTestId('tile')).toBeInTheDocument()
  expect(consoleError).not.toHaveBeenCalled()
  expect(consoleWarn).not.toHaveBeenCalled()
})

test('a drag moves the tile in whole snap steps', () => {
  const wrapper = renderTile()

  fireEvent.mouseDown(wrapper, { clientX: 10, clientY: 10 })
  fireEvent.mouseMove(document, { clientX: 53, clientY: 37 })
  fireEvent.mouseUp(document)

  const match = /translate\((-?\d+)px, (-?\d+)px\)/.exec(wrapper.style.transform)
  expect(match).not.toBeNull()
  const [x, y] = [Number(match?.[1]), Number(match?.[2])]
  expect(x).toBeGreaterThan(0)
  expect(y).toBeGreaterThan(0)
  expect(x % SNAP).toBe(0)
  expect(y % SNAP).toBe(0)
  expect(consoleError).not.toHaveBeenCalled()
  expect(consoleWarn).not.toHaveBeenCalled()
})
