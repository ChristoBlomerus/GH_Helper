import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { CardsFull } from './CardsFull'

const tile = fixtureState().tiles.cards

describe('CardsFull', () => {
  it('gives every character a heading', () => {
    render(<CardsFull tile={tile} />)

    expect(screen.getByRole('heading', { name: 'Berserker' })).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Sawbones' })).toBeInTheDocument()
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
