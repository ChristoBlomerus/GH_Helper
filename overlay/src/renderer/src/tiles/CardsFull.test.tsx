import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { CardsFull } from './CardsFull'

const tile = fixtureState().tiles.cards

describe('CardsFull', () => {
  it('gives every character a heading', () => {
    render(<CardsFull tile={tile} />)

    expect(screen.getByRole('heading', { name: 'Berserker' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: /^Sawbones/ })).toBeInTheDocument()
  })

  it('marks a character that is another player’s as an ally, and not one of yours', () => {
    render(<CardsFull tile={tile} />)

    expect(screen.getByRole('heading', { name: 'Sawbonesally' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Berserker' })).not.toHaveTextContent('ally')
  })

  it('says all hands are shared when they are, and nothing about it otherwise', () => {
    const { rerender } = render(<CardsFull tile={tile} sharing="all" />)
    expect(screen.getByTestId('sharing-note')).toHaveTextContent('All hands shared')

    rerender(<CardsFull tile={tile} sharing="yours" />)
    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()
    rerender(<CardsFull tile={tile} />)
    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()
  })

  it('says why a hand is hidden: because it is another player’s, or because sharing is off', () => {
    const { rerender } = render(<CardsFull tile={tile} sharing="yours" />)
    expect(screen.getByText(/co-op: only your own are shown/)).toBeInTheDocument()

    rerender(<CardsFull tile={tile} sharing="none" />)

    expect(screen.getByText(/card sharing is off/)).toBeInTheDocument()
  })

  it('lists every card with its initiative and what each half does', () => {
    render(<CardsFull tile={tile} />)

    const reckless = within(screen.getByRole('row', { name: /Reckless Offensive/ }))
    expect(reckless.getByText('22')).toBeInTheDocument()
    expect(reckless.getByText('4.9 damage')).toBeInTheDocument()
    expect(reckless.getByText('move 3')).toBeInTheDocument()
    const pact = within(screen.getByRole('row', { name: /Blood Pact/ }))
    expect(pact.getByText('heal 3 · shield 1')).toBeInTheDocument()
    expect(pact.getByText('2.5 damage · move 2 · retaliate 1')).toBeInTheDocument()
  })

  it('marks this round’s cards', () => {
    render(<CardsFull tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Reckless Offensive/ })).getByText('this round')
    ).toBeInTheDocument()
    expect(
      within(screen.getByRole('row', { name: /Blood Pact/ })).queryByText('this round')
    ).not.toBeInTheDocument()
  })

  it('lists every pile and tags a card that is not in hand with where it is', () => {
    const [berserker] = tile.characters
    const [round, hand] = berserker.cards
    const everywhere = {
      ...berserker,
      cards: [
        round,
        hand,
        { ...hand, id: 90, name: 'Spent Card', pile: 'discard' as const },
        { ...hand, id: 91, name: 'Standing Card', pile: 'board' as const },
        { ...hand, id: 92, name: 'Gone Card', pile: 'lost' as const }
      ]
    }
    render(<CardsFull tile={{ ...tile, characters: [everywhere] }} />)

    expect(
      within(screen.getByRole('row', { name: /Spent Card/ })).getByText('discard')
    ).toBeVisible()
    expect(
      within(screen.getByRole('row', { name: /Standing Card/ })).getByText('on the board')
    ).toBeVisible()
    expect(within(screen.getByRole('row', { name: /Gone Card/ })).getByText('lost')).toBeVisible()
    expect(
      within(screen.getByRole('row', { name: /Blood Pact/ })).queryByText(/discard|board/)
    ).toBeNull()
  })

  it('says what losing the card costs and what it could not price', () => {
    render(<CardsFull tile={tile} />)

    const reckless = within(screen.getByRole('row', { name: /Reckless Offensive/ }))
    expect(reckless.getByText('lost: −4 turns')).toHaveClass('t-blood')
    expect(reckless.getByText('also: wound')).toBeInTheDocument()
    expect(
      within(screen.getByRole('row', { name: /Blood Pact/ })).getByText(
        'permanently lost: −4 turns'
      )
    ).toBeInTheDocument()
  })

  it('says where the damage comes from, and how many cards it could not show', () => {
    render(<CardsFull tile={tile} />)

    expect(
      screen.getByText(/the average to one target from the modifier cards left/)
    ).toBeInTheDocument()
    expect(screen.getByText(/1 card is not in the rules data/)).toBeInTheDocument()
  })

  it('says the printed number is used when a deck is not known', () => {
    const unknownDeck = { ...tile.characters[0], deckKnown: false, unknownCards: 0 }
    render(<CardsFull tile={{ ...tile, characters: [unknownDeck] }} />)

    expect(screen.getByText(/the printed number/)).toBeInTheDocument()
    expect(screen.queryByText(/not in the rules data/)).not.toBeInTheDocument()
  })

  it('says when a character’s cards are hidden, or the hand is empty', () => {
    const empty = { ...tile.characters[0], name: 'Brute', cards: [] }
    render(<CardsFull tile={{ ...tile, characters: [tile.characters[1], empty] }} />)

    expect(screen.getByText(/Cards hidden/)).toBeInTheDocument()
    expect(screen.getByText('No cards in hand.')).toBeInTheDocument()
  })

  it('says why there is nothing to show while the rules load', () => {
    render(<CardsFull tile={{ availability: 'loading', characters: [] }} />)

    expect(screen.getByText(/Loading the rules/)).toBeInTheDocument()
  })
})
