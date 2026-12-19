import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import type { TileSet } from '../../../shared/protocol'
import { DeckTile } from './DeckTile'

const tile = fixtureState().tiles.deck
type Row = TileSet['deck']['rows'][number]
const berserker = tile.rows[0]

const withRow = (patch: Partial<Row>): TileSet['deck'] => ({
  ...tile,
  rows: [{ ...berserker, ...patch }]
})

describe('DeckTile with the odds available', () => {
  it('shows cards left, doubles, nulls, bless and curse', () => {
    render(<DeckTile tile={tile} />)

    const section = screen.getByRole('region', { name: 'Berserker' })
    expect(within(section).getByText('14 cards left')).toBeInTheDocument()
    expect(within(section).getByText('×2 2')).toBeInTheDocument()
    expect(within(section).getByText('×0 1')).toBeInTheDocument()
    expect(within(section).getByText('Bless 1')).toBeInTheDocument()
    expect(within(section).getByText('Curse 0')).toBeInTheDocument()
  })

  it('flags a shuffle that is next', () => {
    render(<DeckTile tile={tile} />)

    expect(screen.getByText('Shuffle next')).toBeInTheDocument()
  })

  it('shows no shuffle flag when none is pending', () => {
    render(<DeckTile tile={withRow({ shufflePending: false })} />)

    expect(screen.queryByText('Shuffle next')).not.toBeInTheDocument()
  })

  it('shows the average attack at base 3 with none, advantage and disadvantage, and the chance of 0', () => {
    render(<DeckTile tile={tile} />)

    const odds = screen.getByRole('table', { name: 'Berserker: a base 3 attack' })
    const average = within(odds).getByRole('row', { name: /Average/ })
    expect(
      within(average)
        .getAllByRole('cell')
        .map((cell) => cell.textContent)
    ).toEqual(['3.1', '3.9', '2.4'])
    const zero = within(odds).getByRole('row', { name: /Chance of 0/ })
    expect(
      within(zero)
        .getAllByRole('cell')
        .map((cell) => cell.textContent)
    ).toEqual(['6%', '1%', '12%'])
  })

  it('has a table of base 1 to 6 for when the tile is tall enough to show it', () => {
    render(<DeckTile tile={tile} />)

    const all = screen.getByRole('table', { name: 'Berserker: base attacks 1 to 6' })
    expect(within(all).getByRole('row', { name: /^3/ })).toHaveTextContent('3.1 / 6%')
  })

  it('leaves the base 1 to 6 table out when more than one deck is shown, so no deck is pushed off the tile', () => {
    const second = { ...berserker, id: 'second', name: 'Second' }
    render(<DeckTile tile={{ ...tile, rows: [berserker, second] }} />)

    expect(screen.queryByRole('table', { name: /base attacks 1 to 6/ })).not.toBeInTheDocument()
    expect(screen.getAllByRole('table', { name: /a base 3 attack/ })).toHaveLength(2)
  })

  it('says the odds are as of the phase the deck was read in', () => {
    render(<DeckTile tile={tile} />)

    expect(screen.getByText('As of Select ability cards or long rest')).toBeInTheDocument()
  })

  it('says when the odds are for after the reshuffle', () => {
    render(<DeckTile tile={withRow({ afterReshuffle: true })} />)

    expect(screen.getByText('Odds for after the reshuffle')).toBeInTheDocument()
  })

  it('says how many cards the odds had to leave out', () => {
    render(<DeckTile tile={withRow({ unknownCards: 2 })} />)

    expect(screen.getByText('2 unknown cards left out')).toBeInTheDocument()
    expect(screen.queryByText('1 unknown card left out')).not.toBeInTheDocument()
  })

  it('says it in the singular for one card', () => {
    render(<DeckTile tile={withRow({ unknownCards: 1 })} />)

    expect(screen.getByText('1 unknown card left out')).toBeInTheDocument()
  })

  it('says there are no odds yet for a deck with none', () => {
    render(<DeckTile tile={withRow({ odds: [] })} />)

    expect(screen.getByText('No odds yet')).toBeInTheDocument()
  })

  it('hides another player’s deck in co-op, and says why', () => {
    render(<DeckTile tile={tile} />)

    const section = screen.getByRole('region', { name: /^Sawbones/ })
    expect(within(section).getByText(/Hidden in co-op/)).toBeInTheDocument()
    expect(within(section).queryByText(/cards left/)).not.toBeInTheDocument()
    expect(within(section).queryByRole('table')).not.toBeInTheDocument()
  })

  it('marks another player’s deck as an ally’s, and says when sharing is off', () => {
    const { rerender } = render(<DeckTile tile={tile} />)
    const section = screen.getByRole('region', { name: /^Sawbones/ })
    expect(within(section).getByText('ally')).toBeInTheDocument()
    expect(within(screen.getByRole('region', { name: 'Berserker' })).queryByText('ally')).toBeNull()

    rerender(<DeckTile tile={tile} sharing="none" />)

    expect(screen.getByText(/card sharing is off/)).toBeInTheDocument()
  })

  it('says all hands are shared when they are, and nothing about it otherwise', () => {
    const { rerender } = render(<DeckTile tile={tile} sharing="all" />)
    expect(screen.getByTestId('sharing-note')).toHaveTextContent('All hands shared')

    rerender(<DeckTile tile={tile} />)

    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()
  })

  it('says there are no decks yet when the odds are available but there are no characters', () => {
    render(<DeckTile tile={{ ...tile, rows: [] }} />)

    expect(screen.getByText('No decks yet')).toBeInTheDocument()
  })
})

describe('DeckTile when the odds cannot be worked out', () => {
  const unavailable = (availability: string): TileSet['deck'] => ({
    availability,
    asOfPhase: null,
    rows: []
  })

  it.each([
    ['no-live', /first snapshot from the game/i],
    ['loading', /Loading the rules/i],
    ['missing', /rules export was not found.*Export YML/i],
    ['failed', /rules export could not be read/i]
  ])('says what is wrong for %s, and shows no decks', (availability, message) => {
    render(<DeckTile tile={unavailable(availability)} />)

    expect(screen.getByText(message)).toBeInTheDocument()
    expect(screen.queryByRole('region')).not.toBeInTheDocument()
  })

  it('says so, naming the reason, for a reason it does not know', () => {
    render(<DeckTile tile={unavailable('strange')} />)

    expect(screen.getByText('Deck odds are not available (strange)')).toBeInTheDocument()
  })

  it('warns, rather than waits, for the two reasons the user can fix or report', () => {
    const { container } = render(<DeckTile tile={unavailable('missing')} />)

    expect(container.querySelector('.t-note--warn')).not.toBeNull()
  })

  it('has the test id and title of its tile', () => {
    render(<DeckTile tile={tile} />)

    expect(screen.getByTestId('tile-deck')).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 2, name: 'Deck' })).toBeInTheDocument()
  })
})
