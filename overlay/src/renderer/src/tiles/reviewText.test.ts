import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import {
  byRound,
  figuresText,
  latestRound,
  lineText,
  pendingText,
  rankText,
  turnsText,
  verdictChip,
  type ReviewLine,
  type ReviewRow
} from './reviewText'

const [turnBehind, unweighed, same] = fixtureState().tiles.review.rows

const line: ReviewLine = {
  moments: 9,
  asAdvised: 5,
  adviceBetter: 3,
  yoursBetter: 2,
  unweighed: 1,
  gap: 6.2,
  largestGap: 3.4,
  largestRound: 4,
  predicted: null,
  actual: null
}

describe('verdictChip', () => {
  it('says how far ahead the advice was, in health', () => {
    expect(verdictChip({ ...turnBehind, verdict: 'advice', gap: 2.34 })).toEqual({
      text: 'advice +2.3',
      tone: 'amber'
    })
  })

  it('says how far ahead what was played was, as a positive figure', () => {
    expect(verdictChip({ ...turnBehind, verdict: 'yours', gap: -1.26 })).toEqual({
      text: 'yours +1.3',
      tone: 'moss'
    })
  })

  it('says same for a tie, and that the advisor did not rank a play it never weighed', () => {
    expect(verdictChip({ ...same, verdict: 'same', gap: 0.01 }).text).toBe('same')
    expect(verdictChip(unweighed)).toEqual({ text: 'not weighed', tone: 'plain' })
  })
})

describe('rankText', () => {
  it.each([
    [1, 6, '1st of 6'],
    [2, 6, '2nd of 6'],
    [3, 6, '3rd of 6'],
    [4, 6, '4th of 6'],
    [11, 36, '11th of 36'],
    [12, 36, '12th of 36'],
    [13, 36, '13th of 36'],
    [21, 36, '21st of 36'],
    [22, 36, '22nd of 36']
  ])('reads rank %i of %i as %s', (rank, of, text) => {
    expect(rankText({ ...turnBehind, rank, of })).toBe(text)
  })

  it('says nothing for a play that was not ranked', () => {
    expect(rankText(unweighed)).toBeNull()
  })
})

describe('lineText', () => {
  it('reads the scenario in one line, not a grade', () => {
    expect(lineText(line)).toBe(
      'As advised 5 of 9 · advice ahead by 6.2 in all · most in round 4 (3.4) · your plays ahead twice · 1 not weighed'
    )
  })

  it('leaves out what did not happen', () => {
    expect(lineText({ ...line, adviceBetter: 0, gap: 0, yoursBetter: 0, unweighed: 0 })).toBe(
      'As advised 5 of 9'
    )
  })

  it('does not name the biggest gap when there was only one', () => {
    expect(lineText({ ...line, adviceBetter: 1, yoursBetter: 1, unweighed: 0 })).toBe(
      'As advised 5 of 9 · advice ahead by 6.2 in all · your plays ahead once'
    )
  })

  it('says how many times when it is more than twice', () => {
    expect(lineText({ ...line, adviceBetter: 0, yoursBetter: 4, unweighed: 0 })).toContain(
      'your plays ahead 4 times'
    )
  })
})

describe('figuresText', () => {
  const did = { damage: 7, kills: 1, healing: 0, taken: 3 }

  it('sets each figure beside what was expected of it, saying so once', () => {
    expect(figuresText(did, { damage: 5.43, kills: 1.24, healing: 0, taken: 2.06 })).toBe(
      'dealt 7 (expected 5.4) · kills 1 (1.2) · healed 0 (0) · party took 3 (2.1)'
    )
  })

  it('gives what was done alone when nothing was expected', () => {
    expect(figuresText(did, null)).toBe('dealt 7 · kills 1 · healed 0 · party took 3')
  })
})

describe('turnsText', () => {
  it('reads your turns in the scenario against what was expected of them', () => {
    expect(
      turnsText({
        ...line,
        predicted: { damage: 9.5, kills: 2, healing: 1, taken: 4 },
        actual: { damage: 12, kills: 2, healing: 0, taken: 5 }
      })
    ).toBe('Your turns: dealt 12 (expected 9.5) · kills 2 (2) · healed 0 (1) · party took 5 (4)')
  })

  it('says nothing when no turn has figures', () => {
    expect(turnsText(line)).toBeNull()
  })
})

describe('rounds', () => {
  const rows: ReviewRow[] = [turnBehind, unweighed, same]

  it('takes the rows of the latest round for the tile', () => {
    expect(latestRound(rows).map((row) => row.kind)).toEqual(['turn', 'choice'])
    expect(latestRound([])).toEqual([])
  })

  it('groups every round for the full view, in the order the host sent them', () => {
    expect(byRound(rows).map((group) => [group.round, group.rows.length])).toEqual([
      [5, 2],
      [4, 1]
    ])
  })
})

describe('pendingText', () => {
  it('says how many moments are still being judged', () => {
    expect(pendingText(0)).toBeNull()
    expect(pendingText(1)).toBe('Judging 1 more moment…')
    expect(pendingText(3)).toBe('Judging 3 more moments…')
  })
})
