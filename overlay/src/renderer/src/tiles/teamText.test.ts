import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { helpedParts, judgedText, pendingText, selfishText, teamworkText } from './teamText'

const [berserker, sawbones] = fixtureState().tiles.team.rows

describe('helpedParts', () => {
  it('lists the figures above zero, in a fixed order, each with its own word', () => {
    expect(helpedParts(sawbones.helped).map((part) => `${part.value} ${part.label}`)).toEqual([
      '12 healed',
      '3 shielded',
      '5 damage',
      '6 healing',
      '1 cleanses',
      '2 cards back'
    ])
  })

  it('leaves out what is zero, and is empty when the character did nothing for the others', () => {
    expect(helpedParts(berserker.helped).map((part) => part.label)).toEqual([
      'controlled damage',
      'early kills'
    ])
    expect(
      helpedParts({
        healingGiven: 0,
        shieldAssist: 0,
        damageAssist: 0,
        healAssist: 0,
        cleanseAssist: 0,
        recoverAssist: 0,
        controlledDamage: 0,
        killsBeforeAct: 0
      })
    ).toEqual([])
  })
})

describe('selfishText', () => {
  it('says how many of the judged turns were selfish, and a dash when none has been judged', () => {
    expect(selfishText(berserker)).toBe('1 of 4')
    expect(selfishText(sawbones)).toBe('—')
  })
})

describe('teamworkText', () => {
  it('is a whole percent, or a dash while nothing has been judged', () => {
    expect(teamworkText(0.75)).toBe('75%')
    expect(teamworkText(null)).toBe('—')
  })
})

describe('judgedText', () => {
  it('says how far the judging has got', () => {
    expect(judgedText(0)).toBe('No turns have been judged yet.')
    expect(judgedText(1)).toBe('1 turn judged.')
    expect(judgedText(5)).toBe('5 turns judged.')
  })
})

describe('pendingText', () => {
  it('says how many turns are still to be judged, and nothing when none are', () => {
    expect(pendingText(0)).toBeNull()
    expect(pendingText(1)).toBe('Judging 1 more turn…')
    expect(pendingText(3)).toBe('Judging 3 more turns…')
  })
})
