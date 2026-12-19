import { render, screen, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import type { CatalogueCard } from '../../../shared/protocol'
import { fixtureCatalogue } from '../../../shared/protocolFixtures'
import { CardFace } from './CardFace'

const RECKLESS_OFFENSIVE = 41
const BLOOD_PACT = 42
const BLOOD_HUNGER = 499

function cardOf(id: number): CatalogueCard {
  const card = fixtureCatalogue()
    .classes.flatMap((entry) => entry.cards)
    .find((candidate) => candidate.id === id)
  if (card === undefined) throw new Error(`the fixture has no card ${id}`)
  return card
}

const OWN_HALF = { isDefault: false, loses: false, item: null }

function halfOf(slot: 'top' | 'bottom'): HTMLElement {
  const half = screen.getAllByTestId('card-half').find((element) => element.dataset.half === slot)
  if (half === undefined) throw new Error(`no ${slot} half`)
  return half
}

describe('a card that is only shown', () => {
  test('has its name, its initiative and both halves in full, with nothing outlined or dimmed', () => {
    render(<CardFace card={cardOf(RECKLESS_OFFENSIVE)} size="compact" />)

    expect(screen.getByRole('article', { name: 'Reckless Offensive, initiative 52' })).toBeVisible()
    expect(screen.getByTestId('card-initiative')).toHaveTextContent('52')
    expect(halfOf('top')).toHaveTextContent('Move ➜ 2')
    expect(halfOf('top')).toHaveTextContent('Attack ⚔ 4')
    expect(halfOf('bottom')).toHaveTextContent('Move ➜ 3')
    for (const half of screen.getAllByTestId('card-half')) {
      expect(half).not.toHaveClass('card-half--played')
      expect(half).not.toHaveClass('card-half--dim')
    }
    expect(screen.queryByTestId('card-order')).not.toBeInTheDocument()
  })

  test('marks a half that sends the card to the lost pile, and what it earns', () => {
    render(<CardFace card={cardOf(BLOOD_PACT)} size="full" />)

    expect(halfOf('top')).not.toHaveTextContent('lost')
    expect(halfOf('bottom')).toHaveTextContent('lost')
    expect(halfOf('bottom')).toHaveTextContent('★1')
  })
})

describe('a card a play uses', () => {
  test('outlines the half to play with its order and folds the other half to one dimmed line on the tile', () => {
    render(
      <CardFace
        card={cardOf(RECKLESS_OFFENSIVE)}
        play={{ ...OWN_HALF, slot: 'top', order: 1 }}
        size="compact"
      />
    )

    expect(halfOf('top')).toHaveClass('card-half--played')
    expect(within(halfOf('top')).getByTestId('card-order')).toHaveTextContent('1')
    expect(halfOf('top')).toHaveTextContent('Attack ⚔ 4')
    expect(halfOf('bottom')).toHaveClass('card-half--fold')
    expect(halfOf('bottom')).toHaveTextContent('Bottom: Move ➜ 3')
    expect(halfOf('bottom')).toHaveAttribute('data-played', 'false')
  })

  test('shows both halves in full in the full view, the half not played dimmed', () => {
    render(
      <CardFace
        card={cardOf(RECKLESS_OFFENSIVE)}
        play={{ ...OWN_HALF, slot: 'bottom', order: 2 }}
        size="full"
      />
    )

    expect(halfOf('bottom')).toHaveClass('card-half--played')
    expect(within(halfOf('bottom')).getByTestId('card-order')).toHaveTextContent('2')
    expect(halfOf('top')).toHaveClass('card-half--dim')
    expect(halfOf('top')).not.toHaveClass('card-half--fold')
    expect(halfOf('top')).toHaveTextContent('Move ➜ 2')
    expect(halfOf('top')).toHaveTextContent('Attack ⚔ 4')
  })

  test('marks the half played as the card is lost, and only that half', () => {
    render(
      <CardFace
        card={cardOf(BLOOD_PACT)}
        play={{ ...OWN_HALF, slot: 'bottom', order: 2, loses: true }}
        size="full"
      />
    )

    expect(halfOf('bottom')).toHaveTextContent('lost')
    expect(halfOf('top')).not.toHaveTextContent('lost')
  })

  test('does not mark a lost card when the half played is the one that keeps it', () => {
    render(
      <CardFace
        card={cardOf(BLOOD_PACT)}
        play={{ ...OWN_HALF, slot: 'top', order: 1 }}
        size="full"
      />
    )

    expect(halfOf('top')).not.toHaveTextContent('lost')
    expect(halfOf('bottom')).not.toHaveTextContent('lost')
  })

  test('shows a default action as the default attack or move of the slot, marked default', () => {
    render(
      <CardFace
        card={cardOf(RECKLESS_OFFENSIVE)}
        play={{ ...OWN_HALF, slot: 'top', order: 1, isDefault: true }}
        size="full"
      />
    )

    expect(halfOf('top')).toHaveTextContent('Default ⚔ 2')
    expect(halfOf('top')).toHaveTextContent('default')
    expect(halfOf('top')).not.toHaveTextContent('Move')
  })

  test('says which item lets a half be played', () => {
    render(
      <CardFace
        card={cardOf(BLOOD_PACT)}
        play={{ ...OWN_HALF, slot: 'top', order: 2, item: 'Ring of Haste' }}
        size="full"
      />
    )

    expect(halfOf('top')).toHaveTextContent('via Ring of Haste')
  })

  test('circles the initiative of the card the character leads with', () => {
    const play = { ...OWN_HALF, slot: 'top', order: 1 } as const
    const { rerender } = render(
      <CardFace card={cardOf(BLOOD_PACT)} lead play={play} size="compact" />
    )
    expect(screen.getByTestId('card-initiative')).toHaveClass('card-face__init--lead')

    rerender(<CardFace card={cardOf(BLOOD_PACT)} play={play} size="compact" />)
    expect(screen.getByTestId('card-initiative')).not.toHaveClass('card-face__init--lead')
  })
})

describe('what the catalogue draws', () => {
  test('Blood Hunger reads as a persistent bonus with its sentence and a five-box tracker', () => {
    render(<CardFace card={cardOf(BLOOD_HUNGER)} size="full" />)

    expect(halfOf('top')).toHaveTextContent("After your bear's next five attacks")
    expect(halfOf('top')).toHaveTextContent('stays')
    expect(halfOf('top')).toHaveTextContent('lost')
    expect(screen.getByRole('img', { name: 'XP tracker, 5 boxes' })).toBeVisible()
    expect(halfOf('bottom')).toHaveTextContent('this round')
    expect(halfOf('bottom')).toHaveTextContent('Command')
  })

  test('draws an icon it does not know as its own name, and one it knows as a glyph with its meaning', () => {
    const card = cardOf(RECKLESS_OFFENSIVE)
    const odd: CatalogueCard = {
      ...card,
      top: {
        ...card.top,
        rows: [
          [
            { t: 'text', v: 'Do' },
            { t: 'icon', v: 'Sparkle' },
            { t: 'icon', v: 'Fire' },
            { t: 'amount', v: '?' }
          ]
        ]
      }
    }

    render(<CardFace card={odd} size="full" />)

    expect(within(halfOf('top')).getByRole('img', { name: 'Sparkle' })).toHaveTextContent('Sparkle')
    expect(within(halfOf('top')).getByRole('img', { name: 'Fire' })).toHaveTextContent('F')
    expect(halfOf('top')).toHaveTextContent('?')
  })
})
