// @vitest-environment node
import { fixtureLine } from './protocolFixtures'
import { describe, expect, it } from 'vitest'
import { parseHostLine } from './protocol'

const fixture = fixtureLine

describe('parseHostLine against the host golden files', () => {
  it('reads hello', () => {
    expect(parseHostLine(fixture('hello'))).toEqual({
      kind: 'message',
      message: { v: 1, type: 'hello', host: '0.1.0', mode: 'live' }
    })
  })

  it('reads a status with a journal', () => {
    const parsed = parseHostLine(fixture('status'))

    expect(parsed.kind).toBe('message')
    if (parsed.kind !== 'message' || parsed.message.type !== 'status')
      throw new Error('not a status')
    expect(parsed.message.journal).toEqual({
      file: 'journal-20261119-100000-1.ndjson',
      lines: 1935,
      badLines: 0,
      lagMs: 180
    })
    expect(parsed.message.rules).toEqual({ state: 'loaded', issues: 3 })
    expect(parsed.message.error).toBeNull()
  })

  it('reads a status that carries an error and no journal', () => {
    const parsed = parseHostLine(fixture('status-error'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'status')
      throw new Error('not a status')
    expect(parsed.message.journal).toBeNull()
    expect(parsed.message.error?.code).toBe('journal-folder-missing')
  })

  it('reads pong', () => {
    expect(parseHostLine(fixture('pong'))).toMatchObject({
      kind: 'message',
      message: { type: 'pong', id: 42 }
    })
  })

  it('reads an advice with plays, and a character that has none', () => {
    const parsed = parseHostLine(fixture('advice'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'advice')
      throw new Error('not an advice')
    const { id, status, message, advice } = parsed.message
    expect([id, status, message]).toEqual([42, 'answer', null])
    expect(advice).not.toBeNull()
    expect(advice).toMatchObject({
      round: 3,
      phase: 'ActionSelection',
      provisional: false,
      note: null
    })
    const [berserker, sawbones] = advice?.characters ?? []
    expect(berserker).toMatchObject({ classId: 'BerserkerID', mode: 'turn', complete: true })
    expect(berserker.plays).toHaveLength(2)
    expect(berserker.plays[0]).toMatchObject({
      damage: 4.9,
      kills: 0.6,
      healing: 3,
      damageTaken: 1.3,
      nextRound: 1.5,
      staminaTurns: 1,
      score: 8.1
    })
    expect(berserker.plays[0].steps).toHaveLength(2)
    expect(sawbones).toMatchObject({ mode: 'selection', plays: [] })
    expect(sawbones.unavailable).toContain('not listed')
  })

  it('reads a play from a host that does not say what it does for next round as worth nothing then', () => {
    const older = JSON.parse(fixture('advice')) as {
      advice: { characters: { plays: Record<string, unknown>[] }[] }
    }
    for (const character of older.advice.characters) {
      for (const play of character.plays) delete play.nextRound
    }

    const parsed = parseHostLine(JSON.stringify(older))

    if (parsed.kind !== 'message' || parsed.message.type !== 'advice')
      throw new Error('not an advice')
    const [berserker] = parsed.message.advice?.characters ?? []
    expect(berserker.plays.map((play) => play.nextRound)).toEqual([0, 0])
  })

  it('reads an advice that says why there is no answer', () => {
    const parsed = parseHostLine(fixture('advice-busy'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'advice')
      throw new Error('not an advice')
    expect(parsed.message).toMatchObject({ id: 43, status: 'busy', advice: null })
    expect(parsed.message.message).toContain('still being worked out')
  })

  it('keeps a status it does not know, so a newer host can say more than this overlay understands', () => {
    const line = JSON.stringify({
      v: 1,
      type: 'advice',
      id: 1,
      status: 'something-new',
      message: 'later',
      advice: null
    })

    expect(parseHostLine(line)).toMatchObject({
      kind: 'message',
      message: { type: 'advice', status: 'something-new' }
    })
  })

  it('reads a full state with all five tiles', () => {
    const parsed = parseHostLine(fixture('state'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { scenario, tiles } = parsed.message
    expect(parsed.message.seq).toBe(17)
    expect(scenario).toEqual({
      segment: 2,
      round: 5,
      phase: 'SelectAbilityCardsOrLongRest',
      resumedAtRound: 3,
      finished: false
    })
    expect(tiles.board.monsters).toEqual([
      { faction: 'ally', count: 1, health: 4 },
      { faction: 'enemy', count: 3, health: 17 }
    ])
    expect(tiles.damage.rows[0]).toMatchObject({
      id: 'BerserkerID',
      effectiveDamage: 18,
      conversion: 1
    })
    expect(tiles.damage.rows[1].conversion).toBeNull()
    expect(tiles.damage.byRound).toEqual([29, 0, 12])
    expect(tiles.support.rows[1].tankShareHits).toBeNull()
    expect(tiles.pace.rows[1]).toMatchObject({ longResting: true, xpPerRound: null })
    expect(tiles.deck.rows[0].odds[0].normal).toEqual({ average: 3.125, chanceOfZero: 0.0625 })
    expect(tiles.deck.rows[1]).toMatchObject({ hidden: true, odds: [] })
  })

  it('reads an empty state with a null phase', () => {
    const parsed = parseHostLine(fixture('state-empty'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.scenario.phase).toBeNull()
    expect(parsed.message.tiles.deck.availability).toBe('no-live')
  })
})

describe('parseHostLine on lines it should not trust', () => {
  it.each([
    ['not json at all', 'this is not json'],
    ['an empty line', ''],
    ['a json array', '[1,2,3]'],
    ['a json string', '"hello"'],
    ['no type', '{"v":1}'],
    ['a wrong version', '{"v":2,"type":"hello","host":"0.1.0","mode":"live"}'],
    ['no version', '{"type":"hello","host":"0.1.0","mode":"live"}'],
    [
      'a hello with a mode that does not exist',
      '{"v":1,"type":"hello","host":"0.1.0","mode":"sideways"}'
    ],
    ['a pong without an id', '{"v":1,"type":"pong"}'],
    ['a pong with a fractional id', '{"v":1,"type":"pong","id":1.5}'],
    [
      'a state without tiles',
      '{"v":1,"type":"state","seq":1,"scenario":{"segment":1,"round":0,"phase":null,"resumedAtRound":null,"finished":false}}'
    ],
    [
      'a status whose rules state is unknown',
      '{"v":1,"type":"status","journal":null,"rules":{"state":"maybe","issues":0},"error":null}'
    ]
  ])('marks %s invalid', (_name, line) => {
    expect(parseHostLine(line).kind).toBe('invalid')
  })

  it('says why a line is invalid', () => {
    const parsed = parseHostLine('{"v":1,"type":"pong"}')

    expect(parsed).toMatchObject({ kind: 'invalid' })
    if (parsed.kind === 'invalid') expect(parsed.reason).toContain('pong')
  })

  it('ignores a message type it does not know, as the protocol asks', () => {
    expect(parseHostLine('{"v":1,"type":"telemetry","load":3}')).toEqual({
      kind: 'ignored',
      type: 'telemetry'
    })
  })

  it('ignores fields it does not know', () => {
    const parsed = parseHostLine(
      '{"v":1,"type":"hello","host":"0.1.0","mode":"replay","extra":[1]}'
    )

    expect(parsed).toEqual({
      kind: 'message',
      message: { v: 1, type: 'hello', host: '0.1.0', mode: 'replay' }
    })
  })

  it('does not echo a huge line back in its reason', () => {
    const parsed = parseHostLine('x'.repeat(100_000))

    expect(parsed.kind).toBe('invalid')
    if (parsed.kind === 'invalid') expect(parsed.reason.length).toBeLessThan(300)
  })
})
