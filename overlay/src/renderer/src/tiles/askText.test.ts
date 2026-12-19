import { describe, expect, test } from 'vitest'
import type { AdviceCharacter, AdvicePlay, ScenarioInfo } from '../../../shared/protocol'
import { fixtureAdvice, fixtureState } from '../../../shared/protocolFixtures'
import { answerNote, askedAt, coverageNotes, playFigures, staleness, type Figure } from './askText'

const play: AdvicePlay = {
  title: 'Reckless Offensive top, then Blood Pact bottom',
  steps: [],
  damage: 4.88,
  kills: 0.56,
  healing: 3,
  damageTaken: 1.25,
  nextRound: 0,
  staminaTurns: 1,
  score: 6.63,
  why: '',
  progress: 0,
  opensDoor: false,
  cards: [],
  lead: null,
  rest: null
}

const character: AdviceCharacter = {
  classId: 'BerserkerID',
  name: 'Berserker',
  mode: 'turn',
  unavailable: null,
  weighed: 24,
  possible: 24,
  complete: true,
  notPriced: [],
  plays: []
}

function scenario(round: number, phase: string | null): ScenarioInfo {
  return { ...fixtureState().scenario, round, phase }
}

describe('playFigures', () => {
  test('gives damage, kills, healing, damage taken and the stamina cost, to one decimal', () => {
    const figures = playFigures(play)

    expect(figures.map((figure) => [figure.value, figure.label])).toEqual([
      ['4.9', 'damage'],
      ['0.6', 'kills'],
      ['3', 'healed'],
      ['1.3', 'taken'],
      ['−1', 'stamina turn']
    ])
  })

  test('leaves healing out when the play heals nothing, and says "kill" for exactly one', () => {
    const figures = playFigures({ ...play, healing: 0, kills: 1 })

    expect(figures.map((figure) => figure.label)).toEqual([
      'damage',
      'kill',
      'taken',
      'stamina turn'
    ])
  })

  test('shows a play that costs no stamina as 0, so it can be compared with one that does', () => {
    const stamina = playFigures({ ...play, staminaTurns: 0 }).find((figure) =>
      figure.label.startsWith('stamina')
    )

    expect(stamina).toMatchObject({ value: '0', label: 'stamina turns', tone: 'plain' })
  })

  test('says "turns" for a play that costs two or more', () => {
    const stamina = playFigures({ ...play, staminaTurns: 3 }).find((figure) =>
      figure.label.startsWith('stamina')
    )

    expect(stamina).toMatchObject({ value: '−3', label: 'stamina turns', tone: 'blood' })
  })

  test('colours damage as damage, healing as healing and damage taken as danger, and only when there is some', () => {
    const tones = Object.fromEntries(playFigures(play).map((figure) => [figure.label, figure.tone]))
    expect(tones).toMatchObject({ damage: 'amber', healed: 'moss', taken: 'blood' })

    const untouched = playFigures({ ...play, damageTaken: 0.02 }).find(
      (figure) => figure.label === 'taken'
    )
    expect(untouched).toMatchObject({ value: '0', tone: 'plain' })
  })

  describe('what the play does for next round', () => {
    const next = (nextRound: number): Figure | undefined =>
      playFigures({ ...play, nextRound }).find((figure) => figure.key === 'next')

    test('is shown, signed, between the damage still to take and the stamina cost', () => {
      const labels = playFigures({ ...play, nextRound: 2.04 }).map((figure) => figure.label)

      expect(labels).toEqual(['damage', 'kills', 'healed', 'taken', 'next round', 'stamina turn'])
      expect(next(2.04)).toMatchObject({ value: '+2', label: 'next round', tone: 'moss' })
    })

    test('is shown as a cost, in the colour of danger, when the play gives up more than it gains', () => {
      expect(next(-1.25)).toMatchObject({ value: '−1.3', label: 'next round', tone: 'blood' })
    })

    test('is left out when it rounds to nothing, as healing is', () => {
      expect(next(0)).toBeUndefined()
      expect(next(0.04)).toBeUndefined()
      expect(next(-0.04)).toBeUndefined()
    })
  })
})

describe('the walk to a goal, a door or loot', () => {
  test('is shown in hexes, and a door opened in words', () => {
    const figures = playFigures({ ...play, progress: 3, opensDoor: true })

    expect(figures.filter((figure) => figure.key === 'door' || figure.key === 'progress')).toEqual([
      { key: 'door', value: 'opens', label: 'the door', tone: 'moss' },
      { key: 'progress', value: '3', label: 'hexes closer', tone: 'moss' }
    ])
  })

  test('is left out when the play gets no nearer', () => {
    const keys = [0, -2].flatMap((progress) =>
      playFigures({ ...play, progress }).map((figure) => figure.key)
    )

    expect(keys).not.toContain('progress')
    expect(keys).not.toContain('door')
  })
})

describe('askedAt', () => {
  test('names the round and the phase it was asked in', () => {
    expect(askedAt({ round: 3, phase: 'ActionSelection' })).toBe('Round 3 · Action selection')
  })

  test('names the round alone when the game gave no phase', () => {
    expect(askedAt({ round: 3, phase: null })).toBe('Round 3')
  })
})

describe('staleness', () => {
  const asked = { round: 3, phase: 'ActionSelection' }

  test('is nothing while the game is where it was when the question was asked', () => {
    expect(staleness(asked, scenario(3, 'ActionSelection'))).toBeNull()
  })

  test('is nothing before the first snapshot, when there is nothing to compare with', () => {
    expect(staleness(asked, null)).toBeNull()
  })

  test('says the round has moved on', () => {
    expect(staleness(asked, scenario(4, 'ActionSelection'))).toBe(
      'Asked in round 3; it is round 4 now.'
    )
  })

  test('says the phase has moved on within the same round', () => {
    expect(staleness(asked, scenario(3, 'SelectAbilityCardsOrLongRest'))).toBe(
      'Asked during action selection; the game is in select ability cards or long rest now.'
    )
  })

  test('is nothing when either side has no phase, because there is nothing to say it differs', () => {
    expect(staleness(asked, scenario(3, null))).toBeNull()
    expect(staleness({ round: 3, phase: null }, scenario(3, 'ActionSelection'))).toBeNull()
  })
})

describe('answerNote', () => {
  test('shows the host’s own words for a question it could not answer', () => {
    expect(answerNote(fixtureAdvice('advice-busy'))).toEqual({
      tone: 'quiet',
      text: 'The last question is still being worked out.'
    })
  })

  test.each(['failed', 'rules-failed', 'rules-missing'])(
    'warns when the status is %s, because pressing the key again will not help',
    (status) => {
      const note = answerNote({
        ...fixtureAdvice('advice-busy'),
        status,
        message: 'Look at the log.'
      })

      expect(note).toEqual({ tone: 'warn', text: 'Look at the log.' })
    }
  )

  test('says what the status was when a newer host sends one with no message', () => {
    const note = answerNote({
      ...fixtureAdvice('advice-busy'),
      status: 'something-new',
      message: null
    })

    expect(note).toEqual({ tone: 'quiet', text: 'The host answered “something-new”.' })
  })

  test('says so when an answer arrives with nothing in it', () => {
    const note = answerNote({ ...fixtureAdvice(), advice: null, message: null })

    expect(note).toEqual({ tone: 'quiet', text: 'The host sent no advice.' })
  })
})

describe('coverageNotes', () => {
  test('has nothing to say when every play was weighed and every effect was counted', () => {
    expect(coverageNotes(character)).toEqual([])
  })

  test('warns when time ran out before every play was weighed', () => {
    expect(coverageNotes({ ...character, complete: false, weighed: 9, possible: 24 })).toEqual([
      {
        tone: 'warn',
        text: 'Out of time: 9 of 24 plays weighed, so a better one may be missing.'
      }
    ])
  })

  test('names the effects the numbers leave out', () => {
    expect(coverageNotes({ ...character, notPriced: ['Wound', 'Poison'] })).toEqual([
      { tone: 'quiet', text: 'Effects not counted: Wound, Poison.' }
    ])
  })
})
