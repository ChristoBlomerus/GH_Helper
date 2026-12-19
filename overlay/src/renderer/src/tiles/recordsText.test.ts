import { describe, expect, it } from 'vitest'
import type { TileSet } from '../../../shared/protocol'
import { fixtureState } from '../../../shared/protocolFixtures'
import {
  figureOf,
  newRecordLine,
  newRecords,
  playedText,
  recordNote,
  statLabel,
  type RecordFigure
} from './recordsText'

const records = fixtureState().tiles.records

type Records = TileSet['records']

/** The fixture's one character with its figures replaced. */
function withFigures(figures: RecordFigure[]): Records {
  return { ...records, characters: [{ ...records.characters[0], figures }] }
}

const figure = (over: Partial<RecordFigure> = {}): RecordFigure => ({
  stat: 'damage',
  now: 10,
  best: 8,
  bestScenario: 'S1',
  bestHere: null,
  isNew: true,
  ...over
})

describe('statLabel', () => {
  it('names every stat the host sends in words', () => {
    expect(statLabel('damage')).toBe('Damage dealt')
    expect(statLabel('killsBeforeAct')).toBe('Kills before the enemy acted')
    expect(statLabel('damageInRound')).toBe('Most damage in a round')
  })

  it('gives a stat it does not know as it is, so a newer host still shows something', () => {
    expect(statLabel('somethingNew')).toBe('somethingNew')
  })
})

describe('figureOf', () => {
  it('finds a character’s figure by class and stat', () => {
    expect(figureOf(records, 'BerserkerID', 'damage')).toMatchObject({ now: 21, best: 18 })
  })

  it('gives null for a class that is not in the party, a stat that is not there, or no records at all', () => {
    expect(figureOf(records, 'NobodyID', 'damage')).toBeNull()
    expect(figureOf(records, 'BerserkerID', 'nothing')).toBeNull()
    expect(figureOf(undefined, 'BerserkerID', 'damage')).toBeNull()
  })
})

describe('recordNote', () => {
  it('says what the figure is and what it beat', () => {
    expect(recordNote(figure())).toBe('New record: 10 (was 8)')
  })
})

describe('newRecords', () => {
  it('lists the figures that beat their best, with their names, in order', () => {
    expect(newRecords(records)).toEqual([
      {
        classId: 'BerserkerID',
        name: 'Berserker',
        stat: 'damage',
        label: 'Damage dealt',
        now: 21,
        was: 18
      }
    ])
  })

  it('does not celebrate a new high of damage taken', () => {
    const only = withFigures([figure({ stat: 'damageTaken' })])

    expect(newRecords(only)).toEqual([])
  })

  it('lists nothing without records', () => {
    expect(newRecords(undefined)).toEqual([])
  })
})

describe('newRecordLine', () => {
  it('reads as a sentence about the character', () => {
    const [first] = newRecords(records)

    expect(newRecordLine(first)).toBe('Berserker: Damage dealt 21 (was 18)')
  })
})

describe('playedText', () => {
  it('says the first scenario sets the bars, then counts the finished ones', () => {
    expect(playedText(0)).toContain('the first one sets the figures to beat')
    expect(playedText(1)).toBe('Set against 1 finished scenario of this campaign.')
    expect(playedText(3)).toBe('Set against 3 finished scenarios of this campaign.')
  })
})
