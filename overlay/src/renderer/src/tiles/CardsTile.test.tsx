import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { CardsTile } from './CardsTile'

const tile = fixtureState().tiles.cards
const berserker = tile.characters[0]

describe('CardsTile', () => {
  it('shows each character’s best attack: its average damage, the card and the half', () => {
    render(<CardsTile tile={tile} />)

    const row = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(row.getByText('4.9', { selector: '.t-big' })).toHaveClass('t-amber')
    expect(row.getByText('Reckless Offensive, top')).toBeInTheDocument()
  })

  it('shows the best heal or shield, what it does, and what losing the card costs', () => {
    render(<CardsTile tile={tile} />)

    const row = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(row.getByText('4', { selector: '.t-big' })).toHaveClass('t-moss')
    expect(row.getByText('Blood Pact, top: heal 3 · shield 1')).toBeInTheDocument()
    expect(row.getByText('permanently lost: −4 turns')).toHaveClass('t-blood')
  })

  it('says when a character’s cards are hidden (co-op), rather than showing nothing', () => {
    render(<CardsTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Sawbones/ })).getByText(/Cards hidden/)
    ).toBeInTheDocument()
  })

  it('says when a character has no cards in hand', () => {
    render(<CardsTile tile={{ ...tile, characters: [{ ...berserker, cards: [] }] }} />)

    expect(screen.getByText('No cards in hand')).toBeInTheDocument()
  })

  it('says there are no cards in hand when only a discard or lost pile is listed', () => {
    const spent = berserker.cards.map((card) => ({
      ...card,
      inRound: false,
      pile: 'discard' as const
    }))
    render(<CardsTile tile={{ ...tile, characters: [{ ...berserker, cards: spent }] }} />)

    expect(screen.getByText('No cards in hand')).toBeInTheDocument()
  })

  it('shows a dash where no card can do that', () => {
    const attackOnly = { ...berserker, cards: [berserker.cards[0]] }
    render(<CardsTile tile={{ ...tile, characters: [attackOnly] }} />)

    expect(
      within(screen.getByRole('row', { name: /Berserker/ })).getByText('—')
    ).toBeInTheDocument()
  })

  it('marks damage as the printed number when the deck is not known', () => {
    render(<CardsTile tile={{ ...tile, characters: [{ ...berserker, deckKnown: false }] }} />)

    expect(screen.getByText('printed number')).toBeInTheDocument()
  })

  it('explains what the numbers leave out, and where every card is', () => {
    render(<CardsTile tile={tile} />)

    expect(screen.getByText(/perks, items and the board are not counted/)).toBeInTheDocument()
    expect(screen.getByText(/Shift\+F9, then Cards/)).toBeInTheDocument()
  })

  it.each([
    ['no-live', /Waiting for the first snapshot/],
    ['loading', /Loading the rules/],
    ['missing', /rules export was not found/],
    ['failed', /could not be read/]
  ])('says why there is nothing to show when it is %s', (availability, text) => {
    render(<CardsTile tile={{ availability, characters: [] }} />)

    expect(screen.getByText(text)).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('marks a character that is another player’s as an ally, and not one of yours', () => {
    render(<CardsTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Sawbones/ })).getByText('ally')
    ).toBeInTheDocument()
    expect(within(screen.getByRole('row', { name: /Berserker/ })).queryByText('ally')).toBeNull()
  })

  it('says all hands are shared when they are, and nothing about it otherwise', () => {
    const { rerender } = render(<CardsTile tile={tile} sharing="all" />)
    expect(screen.getByTestId('sharing-note')).toHaveTextContent('All hands shared')

    rerender(<CardsTile tile={tile} sharing="yours" />)

    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()
  })

  it('says why a hand is hidden: another player’s, or sharing is off', () => {
    const { rerender } = render(<CardsTile tile={tile} sharing="yours" />)
    expect(screen.getByText(/co-op: only your own are shown/)).toBeInTheDocument()

    rerender(<CardsTile tile={tile} sharing="none" />)

    expect(screen.getByText(/card sharing is off/)).toBeInTheDocument()
  })

  it('says so when the live data has no characters yet', () => {
    render(<CardsTile tile={{ availability: 'ok', characters: [] }} />)

    expect(screen.getByText('No characters yet')).toBeInTheDocument()
  })

  it('has the test id and title of its tile', () => {
    render(<CardsTile tile={tile} />)

    expect(screen.getByTestId('tile-cards')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Cards' })).toBeInTheDocument()
  })
})
