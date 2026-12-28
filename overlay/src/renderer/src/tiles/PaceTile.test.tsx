import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { PaceTile } from './PaceTile'

const tile = fixtureState().tiles.pace

describe('PaceTile', () => {
  it('shows each character’s hand, discard and lost cards, and turns left', () => {
    render(<PaceTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('3', { selector: '.t-pile--hand' })).toBeInTheDocument()
    expect(within(row).getByText('6', { selector: '.t-pile--discard' })).toBeInTheDocument()
    expect(within(row).getByText('1', { selector: '.t-pile--lost' })).toBeInTheDocument()
    expect(within(row).getByText('17', { selector: '.t-turns' })).toBeInTheDocument()
  })

  it('shows what one more lost card would cost, the damage negated by cards, and XP', () => {
    render(<PaceTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('−4')).toBeInTheDocument()
    expect(within(row).getByText('2', { selector: '.t-negated' })).toBeInTheDocument()
    expect(within(row).getByText('3', { selector: '.t-xp' })).toBeInTheDocument()
    expect(within(row).getByText('1 a round')).toBeInTheDocument()
  })

  it('leaves out XP per round while there is none to show', () => {
    render(<PaceTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Sawbones/ })
    expect(within(row).queryByText(/a round/)).not.toBeInTheDocument()
  })

  it('highlights the party’s lowest turns left, and says so for a screen reader', () => {
    render(<PaceTile tile={tile} />)

    const berserker = screen.getByRole('row', { name: /Berserker/ })
    const sawbones = screen.getByRole('row', { name: /Sawbones/ })
    expect(berserker.querySelector('.t-turns')).toHaveClass('t-lowest')
    expect(within(berserker).getByText('fewest turns left')).toBeInTheDocument()
    expect(sawbones.querySelector('.t-turns')).not.toHaveClass('t-lowest')
  })

  it('highlights every character tied for the lowest, when someone has more', () => {
    const rows = [
      ...tile.rows.map((row) => ({ ...row, turnsLeft: 12 })),
      { ...tile.rows[0], id: 'third', name: 'Third', turnsLeft: 20 }
    ]

    render(<PaceTile tile={{ rows }} />)

    expect(document.querySelectorAll('.t-lowest')).toHaveLength(2)
  })

  it('singles nobody out when everyone is tied', () => {
    const tied = { rows: tile.rows.map((row) => ({ ...row, turnsLeft: 12 })) }

    render(<PaceTile tile={tied} />)

    expect(document.querySelector('.t-lowest')).toBeNull()
  })

  it('does not single anyone out when there is only one character', () => {
    render(<PaceTile tile={{ rows: tile.rows.slice(0, 1) }} />)

    expect(document.querySelector('.t-lowest')).toBeNull()
  })

  it('marks a character who is long resting', () => {
    render(<PaceTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Sawbones/ })).getByText('long rest')
    ).toBeInTheDocument()
    expect(
      within(screen.getByRole('row', { name: /Berserker/ })).queryByText('long rest')
    ).toBeNull()
  })

  it('sizes the card strip by the piles, leaving out a pile that is empty', () => {
    render(<PaceTile tile={tile} />)

    const strip = screen.getByRole('row', { name: /Sawbones/ }).querySelector('.t-strip')
    expect(strip?.querySelector<HTMLElement>('.t-strip__hand')?.style.flexGrow).toBe('3')
    expect(strip?.querySelector<HTMLElement>('.t-strip__discard')?.style.flexGrow).toBe('7')
    expect(strip?.querySelector('.t-strip__lost')).toBeNull()
  })

  it('explains the three piles once', () => {
    const { container } = render(<PaceTile tile={tile} />)

    const legend = container.querySelector<HTMLElement>('.t-legend')
    expect(legend).toHaveTextContent('Hand')
    expect(legend).toHaveTextContent('Discard')
    expect(legend).toHaveTextContent('Lost')
  })

  it('labels each pile count for a screen reader, since the colours do not speak', () => {
    render(<PaceTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(row.querySelector('.t-pile--hand')).toHaveTextContent('Hand 3')
    expect(row.querySelector('.t-pile--discard')).toHaveTextContent('Discard 6')
    expect(row.querySelector('.t-pile--lost')).toHaveTextContent('Lost 1')
  })

  describe('cards on the board', () => {
    const withActive = {
      rows: [
        { ...tile.rows[0], active: 3, activeLost: 1, activeBack: 9, activeBurnt: 4 },
        tile.rows[1]
      ]
    }
    const none = { active: 0, activeLost: 0, activeBack: 0, activeBurnt: 0 }

    it('counts the active cards that come back to the discard pile as their own pile', () => {
      render(<PaceTile tile={withActive} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-pile--active')).toHaveTextContent('On board 2')
    })

    it('adds the active cards that will be lost to the lost count as a pending number', () => {
      render(<PaceTile tile={withActive} />)

      const lost = screen.getByRole('row', { name: /Berserker/ }).querySelector('.t-pile--lost')
      expect(lost).toHaveTextContent('Lost 1')
      expect(lost?.querySelector('.t-pending')).toHaveTextContent('+1')
      expect(lost?.querySelector('.t-pending .t-sr')).toHaveTextContent(
        'lost when the active cards end'
      )
    })

    it('says how many turns the returning cards will give back', () => {
      render(<PaceTile tile={withActive} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-back')).toHaveTextContent('+9 when back')
    })

    it('says how many turns the cards that will be lost cost, which Turns already leaves out', () => {
      render(<PaceTile tile={withActive} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-burnt')).toHaveTextContent('−4 burnt')
    })

    it('shows the pending lost cards and the returning ones in the strip', () => {
      render(<PaceTile tile={withActive} />)

      const strip = screen.getByRole('row', { name: /Berserker/ }).querySelector('.t-strip')
      expect(strip?.querySelector<HTMLElement>('.t-strip__active')?.style.flexGrow).toBe('2')
      expect(strip?.querySelector<HTMLElement>('.t-strip__pending')?.style.flexGrow).toBe('1')
    })

    it('leaves all of it out for a character with nothing on the board', () => {
      render(<PaceTile tile={withActive} />)

      const sawbones = screen.getByRole('row', { name: /Sawbones/ })
      expect(sawbones.querySelector('.t-pile--active')).toBeNull()
      expect(sawbones.querySelector('.t-pending')).toBeNull()
      expect(sawbones.querySelector('.t-back')).toBeNull()
      expect(sawbones.querySelector('.t-burnt')).toBeNull()
      expect(sawbones.querySelector('.t-strip__active')).toBeNull()
      expect(sawbones.querySelector('.t-strip__pending')).toBeNull()
    })

    it('explains the on board pile and the pending lost number in the legend, only while they are shown', () => {
      const quiet = { rows: tile.rows.map((row) => ({ ...row, ...none })) }
      const { container, rerender } = render(<PaceTile tile={quiet} />)
      expect(container.querySelector('.t-legend')).not.toHaveTextContent('On board')
      expect(container.querySelector('.t-legend')).not.toHaveTextContent('lost when it ends')

      rerender(<PaceTile tile={withActive} />)
      expect(container.querySelector('.t-legend')).toHaveTextContent('On board, back when it ends')
      expect(container.querySelector('.t-legend')).toHaveTextContent(
        '+n on board, lost when it ends'
      )
    })

    it('describes every active card indicator in the footnote, even when none is on the board', () => {
      const quiet = { rows: tile.rows.map((row) => ({ ...row, ...none })) }

      const { container } = render(<PaceTile tile={quiet} />)

      const foot = container.querySelector('.t-foot')
      expect(foot).toHaveTextContent('On board:')
      expect(foot).toHaveTextContent('+n:')
      expect(foot).toHaveTextContent('When back:')
      expect(foot).toHaveTextContent('Burnt:')
    })

    it('counts cards that are all lost on the board as pending only, with nothing coming back', () => {
      const allLost = {
        rows: [{ ...tile.rows[0], active: 2, activeLost: 2, activeBack: 0, activeBurnt: 5 }]
      }

      render(<PaceTile tile={allLost} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-pile--active')).toBeNull()
      expect(berserker.querySelector('.t-pending')).toHaveTextContent('+2')
      expect(berserker.querySelector('.t-back')).toBeNull()
      expect(berserker.querySelector('.t-burnt')).toHaveTextContent('−5 burnt')
    })

    it('counts cards that all come back as on board only, with nothing burnt', () => {
      const allBack = {
        rows: [{ ...tile.rows[0], active: 2, activeLost: 0, activeBack: 7, activeBurnt: 0 }]
      }

      render(<PaceTile tile={allBack} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-pile--active')).toHaveTextContent('On board 2')
      expect(berserker.querySelector('.t-pending')).toBeNull()
      expect(berserker.querySelector('.t-back')).toHaveTextContent('+7 when back')
      expect(berserker.querySelector('.t-burnt')).toBeNull()
    })
  })

  it('says no cards have been seen yet when there are no characters', () => {
    render(<PaceTile tile={{ rows: [] }} />)

    expect(screen.getByText('No cards seen yet')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  describe('a card that brings lost cards back', () => {
    it('shows the turns the cards pay for with it, under the turns, for the character who has one', () => {
      render(<PaceTile tile={tile} />)

      const berserker = screen.getByRole('row', { name: /Berserker/ })
      expect(berserker.querySelector('.t-recover')).toHaveTextContent('21 with Reviving Ether')
      expect(berserker.querySelector('.t-turns')).toHaveTextContent('17')
    })

    it('shows nothing for a character with no such card to play', () => {
      render(<PaceTile tile={tile} />)

      expect(screen.getByRole('row', { name: /Sawbones/ }).querySelector('.t-recover')).toBeNull()
    })

    it('explains the line in the footnote only while it is shown', () => {
      const none = { rows: tile.rows.map((row) => ({ ...row, recovery: null })) }
      const { container, rerender } = render(<PaceTile tile={none} />)
      expect(container.querySelector('.t-foot')).not.toHaveTextContent('With a card')

      rerender(<PaceTile tile={tile} />)
      expect(container.querySelector('.t-foot')).toHaveTextContent(
        'With a card: the turns the cards pay for if it is played to bring the lost cards back.'
      )
    })
  })

  it('has the test id and title of its tile', () => {
    render(<PaceTile tile={tile} />)

    expect(screen.getByTestId('tile-pace')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Pace' })).toBeInTheDocument()
  })
})
