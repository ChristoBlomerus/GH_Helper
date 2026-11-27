import { fireEvent, render, screen, within } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'
import { Toolbar } from './Toolbar'

describe('Toolbar', () => {
  it('lists Home first, then every tile in the tiles’ order', () => {
    render(<Toolbar page="home" onSelect={() => {}} />)

    const labels = within(screen.getByRole('navigation', { name: 'Overlay pages' }))
      .getAllByRole('button')
      .map((button) => button.textContent)
    expect(labels).toEqual([
      'Home',
      'Board',
      'Pace',
      'Damage',
      'Support',
      'Deck',
      'Threat',
      'Win chance',
      'Cards',
      'What next?'
    ])
  })

  it('marks the page being shown', () => {
    render(<Toolbar page="cards" onSelect={() => {}} />)

    expect(screen.getByRole('button', { name: 'Cards' })).toHaveAttribute('aria-current', 'page')
    expect(screen.getByRole('button', { name: 'Home' })).not.toHaveAttribute('aria-current')
  })

  it('asks for the page that was clicked', () => {
    const onSelect = vi.fn()
    render(<Toolbar page="home" onSelect={onSelect} />)

    fireEvent.click(screen.getByRole('button', { name: 'Damage' }))
    fireEvent.click(screen.getByRole('button', { name: 'Home' }))

    expect(onSelect.mock.calls).toEqual([['damage'], ['home']])
  })

  it('says how to get back to the game', () => {
    render(<Toolbar page="home" onSelect={() => {}} />)

    expect(screen.getByText('Shift+F9: back to the game')).toBeInTheDocument()
  })
})
