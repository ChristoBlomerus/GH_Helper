import { describe, expect, it } from 'vitest'
import { DASH, factionLabel, humanizePhase, oneDecimal, percent, signed } from './format'

describe('percent', () => {
  it('rounds a fraction to a whole percent', () => {
    expect(percent(0.3077)).toBe('31%')
    expect(percent(1)).toBe('100%')
    expect(percent(0)).toBe('0%')
  })

  it('shows a dash while there is nothing to divide yet', () => {
    expect(percent(null)).toBe(DASH)
  })
})

describe('oneDecimal', () => {
  it('drops a trailing .0 and keeps one decimal otherwise', () => {
    expect(oneDecimal(1)).toBe('1')
    expect(oneDecimal(1.5)).toBe('1.5')
    expect(oneDecimal(3.125)).toBe('3.1')
    expect(oneDecimal(0)).toBe('0')
  })

  it('prints a figure the host already rounded to one decimal as it is', () => {
    expect(oneDecimal(1.7)).toBe('1.7')
    expect(oneDecimal(2.4)).toBe('2.4')
    expect(oneDecimal(-0.3)).toBe('-0.3')
  })

  it('shows a dash for nothing', () => {
    expect(oneDecimal(null)).toBe(DASH)
  })
})

describe('signed', () => {
  it('puts a plus on gains and a true minus on losses, to one decimal', () => {
    expect(signed(1.5)).toBe('+1.5')
    expect(signed(10.86)).toBe('+10.9')
    expect(signed(-2)).toBe('−2')
    expect(signed(-0.76)).toBe('−0.8')
  })

  it('shows plain 0 when it rounds to nothing, and a dash for nothing', () => {
    expect(signed(0)).toBe('0')
    expect(signed(0.04)).toBe('0')
    expect(signed(-0.04)).toBe('0')
    expect(signed(null)).toBe(DASH)
  })
})

describe('humanizePhase', () => {
  it('turns the game’s phase name into a sentence', () => {
    expect(humanizePhase('SelectAbilityCardsOrLongRest')).toBe('Select ability cards or long rest')
    expect(humanizePhase('Action')).toBe('Action')
  })

  it('shows a dash when there is no phase', () => {
    expect(humanizePhase(null)).toBe(DASH)
  })
})

describe('factionLabel', () => {
  it('names the sides the way a player does, and capitalises anything else', () => {
    expect(factionLabel('enemy')).toBe('Enemies')
    expect(factionLabel('ally')).toBe('Allies')
    expect(factionLabel('objective')).toBe('Objective')
  })

  it('tells a second enemy side from the first, and names the neutral one', () => {
    expect(factionLabel('enemy2')).toBe('Second enemies')
    expect(factionLabel('neutral')).toBe('Neutral')
  })

  it('shows a dash for an empty name, and does not take a property of Object for a side', () => {
    expect(factionLabel('')).toBe(DASH)
    expect(factionLabel('toString')).toBe('ToString')
  })
})
