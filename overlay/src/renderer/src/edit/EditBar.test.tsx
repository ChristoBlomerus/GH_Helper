import { act, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi, type Mock } from 'vitest'
import type { TileId } from '../../../shared/layout'
import { EditBar } from './EditBar'

interface RenderedBar {
  onShow: Mock<(id: TileId) => void>
  onReset: Mock<() => void>
  onUndoReset: Mock<() => void>
}

function renderBar(overrides: { hidden?: TileId[]; canUndoReset?: boolean } = {}): RenderedBar {
  const onShow = vi.fn()
  const onReset = vi.fn()
  const onUndoReset = vi.fn()
  render(
    <EditBar
      hidden={overrides.hidden ?? []}
      canUndoReset={overrides.canUndoReset ?? false}
      onShow={onShow}
      onReset={onReset}
      onUndoReset={onUndoReset}
    />
  )
  return { onShow, onReset, onUndoReset }
}

beforeEach(() => {
  vi.useFakeTimers()
})
afterEach(() => {
  vi.useRealTimers()
})

describe('the hint', () => {
  it('says how to move, resize and remove a tile on Home', () => {
    renderBar()

    expect(screen.getByText(/drag a tile by its title/i)).toBeInTheDocument()
    expect(screen.getByText(/✕ removes it/)).toBeInTheDocument()
  })
})

describe('the palette of hidden tiles', () => {
  it('offers each hidden tile by its title, and shows it when clicked', () => {
    const { onShow } = renderBar({ hidden: ['damage', 'deck'] })

    expect(screen.getByRole('button', { name: 'Show Damage' })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Show Deck' }))

    expect(onShow).toHaveBeenCalledWith('deck')
    expect(onShow).toHaveBeenCalledTimes(1)
  })

  it('says every tile is shown when none is hidden', () => {
    renderBar({ hidden: [] })

    expect(screen.queryByRole('button', { name: /^Show / })).not.toBeInTheDocument()
    expect(screen.getByText('All tiles are shown')).toBeInTheDocument()
  })
})

describe('reset and undo', () => {
  it('resets the layout from its button', () => {
    const { onReset } = renderBar()

    fireEvent.click(screen.getByRole('button', { name: 'Reset layout' }))

    expect(onReset).toHaveBeenCalledTimes(1)
  })

  it('offers no undo until there is a reset to undo', () => {
    renderBar({ canUndoReset: false })

    expect(screen.queryByRole('button', { name: /Undo reset/ })).not.toBeInTheDocument()
  })

  it('undoes the reset from its button', () => {
    const { onUndoReset } = renderBar({ canUndoReset: true })

    fireEvent.click(screen.getByRole('button', { name: 'Undo reset' }))

    expect(onUndoReset).toHaveBeenCalledTimes(1)
  })
})

describe('the pointer diagnostic', () => {
  it('counts the pointer events the window receives', () => {
    renderBar()
    expect(screen.getByTestId('input-counters')).toHaveTextContent('down 0')
    expect(screen.getByTestId('input-counters')).toHaveTextContent('recovered 0')

    act(() => {
      window.dispatchEvent(new Event('pointerdown'))
      vi.advanceTimersByTime(300)
    })

    expect(screen.getByTestId('input-counters')).toHaveTextContent('down 1')
  })
})
