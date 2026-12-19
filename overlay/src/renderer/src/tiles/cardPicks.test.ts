import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import {
  bestAttack,
  bestSupport,
  effectName,
  halfParts,
  lossText,
  type CardRow,
  type Half
} from './cardPicks'

const berserker = fixtureState().tiles.cards.characters[0]

const half = (overrides: Partial<Half>): Half => ({
  damage: 0,
  heal: 0,
  shield: 0,
  retaliate: 0,
  move: 0,
  lostTurns: 0,
  pile: 'discard',
  unpriced: [],
  ...overrides
})

const card = (id: number, top: Partial<Half>, bottom: Partial<Half> = {}): CardRow => ({
  id,
  name: `Card ${id}`,
  initiative: 50,
  inRound: false,
  pile: 'hand',
  top: half(top),
  bottom: half(bottom)
})

describe('bestAttack', () => {
  it('picks the half with the most expected damage', () => {
    const pick = bestAttack(berserker.cards)

    expect(pick?.card.name).toBe('Reckless Offensive')
    expect(pick?.side).toBe('top')
  })

  it('on a tie keeps the card: the half that loses fewer turns wins', () => {
    const pick = bestAttack([
      card(1, { damage: 3, pile: 'lost', lostTurns: 3 }),
      card(2, {}, { damage: 3 })
    ])

    expect([pick?.card.id, pick?.side]).toEqual([2, 'bottom'])
  })

  it('finds nothing when no half deals damage', () => {
    expect(bestAttack([card(1, { heal: 2 })])).toBeNull()
    expect(bestAttack([])).toBeNull()
  })

  it('looks only at cards that can still be played: not the discard, the board or the lost pile', () => {
    const strong = { damage: 9, heal: 9 }
    const unplayable = (['discard', 'board', 'lost'] as const).map((pile, index) => ({
      ...card(10 + index, strong),
      pile
    }))
    const round = { ...card(2, { damage: 3 }), pile: 'round' as const }

    expect(bestAttack([...unplayable, card(1, { damage: 2 })])?.card.id).toBe(1)
    expect(bestAttack([...unplayable, round])?.card.id).toBe(2)
    expect(bestAttack(unplayable)).toBeNull()
    expect(bestSupport(unplayable)).toBeNull()
  })
})

describe('bestSupport', () => {
  it('picks the half with the most healing and shield together', () => {
    const pick = bestSupport(berserker.cards)

    expect(pick?.card.name).toBe('Blood Pact')
    expect(pick?.side).toBe('top')
  })

  it('finds nothing when no half heals or shields', () => {
    expect(bestSupport([card(1, { damage: 2, retaliate: 1 })])).toBeNull()
  })
})

describe('halfParts', () => {
  it('says what a half does, in a fixed order, to one decimal place', () => {
    expect(halfParts(half({ damage: 4.875, move: 2, heal: 3, shield: 1, retaliate: 1 }))).toEqual([
      '4.9 damage',
      'move 2',
      'heal 3',
      'shield 1',
      'retaliate 1'
    ])
  })

  it('is empty for a half with nothing priced', () => {
    expect(halfParts(half({ unpriced: ['Stun'] }))).toEqual([])
  })
})

describe('lossText', () => {
  it('says nothing for a half that discards the card', () => {
    expect(lossText(half({}))).toBeNull()
  })

  it('says where a lost card goes and the turns it costs', () => {
    expect(lossText(half({ pile: 'lost', lostTurns: 4 }))).toBe('lost: −4 turns')
    expect(lossText(half({ pile: 'permanently-lost', lostTurns: 1 }))).toBe(
      'permanently lost: −1 turn'
    )
    expect(lossText(half({ pile: 'lost', lostTurns: 0 }))).toBe('lost')
  })
})

describe('effectName', () => {
  it('turns the game’s ability type into words', () => {
    expect(effectName('AddActiveBonus')).toBe('add active bonus')
    expect(effectName('Wound')).toBe('wound')
  })
})
