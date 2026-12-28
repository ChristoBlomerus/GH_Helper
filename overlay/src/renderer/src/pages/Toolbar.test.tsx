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
      'What next?',
      'Review',
      'Goal',
      'Key moments',
      'Records',
      'Team synergy'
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

  describe('the cards shared choice', () => {
    const SHARING = { mode: 'yours', canChoose: true } as const

    it('is not shown until main has said what the choice is', () => {
      render(<Toolbar page="home" onSelect={() => {}} sharing={null} />)

      expect(screen.queryByRole('group', { name: 'Cards shared' })).toBeNull()
    })

    it('offers the tray’s three choices and presses the current one', () => {
      render(<Toolbar page="home" onSelect={() => {}} sharing={{ mode: 'all', canChoose: true }} />)

      const group = within(screen.getByRole('group', { name: 'Cards shared' }))
      expect(group.getAllByRole('button').map((button) => button.textContent)).toEqual([
        'Yours',
        'Everyone’s',
        'Nobody’s'
      ])
      expect(group.getByRole('button', { name: 'Everyone’s' })).toHaveAttribute(
        'aria-pressed',
        'true'
      )
      expect(group.getByRole('button', { name: 'Yours' })).toHaveAttribute('aria-pressed', 'false')
    })

    it('asks for the choice that was clicked', () => {
      const onChooseSharing = vi.fn()
      render(
        <Toolbar
          page="home"
          onSelect={() => {}}
          sharing={SHARING}
          onChooseSharing={onChooseSharing}
        />
      )

      fireEvent.click(screen.getByRole('button', { name: 'Nobody’s' }))

      expect(onChooseSharing.mock.calls).toEqual([['none']])
    })

    it('is disabled, with the tray’s hint, until the plugin is in place', () => {
      const onChooseSharing = vi.fn()
      render(
        <Toolbar
          page="home"
          onSelect={() => {}}
          sharing={{ mode: 'yours', canChoose: false }}
          onChooseSharing={onChooseSharing}
        />
      )

      const choice = screen.getByRole('button', { name: 'Everyone’s' })
      expect(choice).toBeDisabled()
      fireEvent.click(choice)
      expect(onChooseSharing).not.toHaveBeenCalled()
      expect(screen.getByText('Needs the game plugin: install it first')).toBeInTheDocument()
    })

    it('shows no hint when the choice can be made', () => {
      render(<Toolbar page="home" onSelect={() => {}} sharing={SHARING} />)

      expect(screen.queryByText('Needs the game plugin: install it first')).toBeNull()
    })
  })
})
