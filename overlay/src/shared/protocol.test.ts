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
      score: 8.1,
      progress: 3,
      opensDoor: false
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

  it('reads a play from a host that says nothing of the walk as going nowhere', () => {
    const older = JSON.parse(fixture('advice')) as {
      advice: { characters: { plays: Record<string, unknown>[] }[] }
    }
    for (const character of older.advice.characters) {
      for (const play of character.plays) {
        delete play.progress
        delete play.opensDoor
      }
    }

    const parsed = parseHostLine(JSON.stringify(older))

    if (parsed.kind !== 'message' || parsed.message.type !== 'advice')
      throw new Error('not an advice')
    const [berserker] = parsed.message.advice?.characters ?? []
    expect(berserker.plays.map((play) => [play.progress, play.opensDoor])).toEqual([
      [0, false],
      [0, false]
    ])
  })

  it('reads the party plan, with the seat of an ally whose cards are chosen already', () => {
    const parsed = parseHostLine(fixture('plan'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'plan') throw new Error('not a plan')
    const [plagueherald, soothsinger] = parsed.message.plan?.characters ?? []
    expect([plagueherald.ally, plagueherald.fixed]).toEqual([true, true])
    expect([soothsinger.ally, soothsinger.fixed]).toEqual([false, false])
    expect(plagueherald.cards.map((card) => card.cardId)).toEqual([41, 42])
    expect(soothsinger.rest).toBe('long')
  })

  it('reads a plan from a host that does not mark allies as every seat being your own character', () => {
    const older = JSON.parse(fixture('plan')) as {
      plan: { characters: Record<string, unknown>[] }
    }
    for (const seat of older.plan.characters) {
      delete seat.ally
      delete seat.fixed
    }

    const parsed = parseHostLine(JSON.stringify(older))

    if (parsed.kind !== 'message' || parsed.message.type !== 'plan') throw new Error('not a plan')
    expect(parsed.message.plan?.characters.map((seat) => [seat.ally, seat.fixed])).toEqual([
      [false, false],
      [false, false]
    ])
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
      finished: false,
      sharing: 'all'
    })
    expect(tiles.deck.rows.map((row) => [row.id, row.yours])).toEqual([
      ['BerserkerID', true],
      ['SawbonesID', false]
    ])
    expect(tiles.cards.characters.map((character) => [character.id, character.yours])).toEqual([
      ['BerserkerID', true],
      ['SawbonesID', false]
    ])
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
    expect(tiles.support.rows[3].tankShareHits).toBeNull()
    expect(tiles.damage.rows.map((row) => [row.id, row.kind, row.owner])).toEqual([
      ['BerserkerID', 'character', null],
      ['BeastTyrantBearID', 'summon', 'BerserkerID'],
      ['BerserkerID', 'total', null],
      ['SawbonesID', 'character', null]
    ])
    expect(tiles.support.rows.map((row) => row.kind)).toEqual([
      'character',
      'summon',
      'total',
      'character'
    ])
    expect(tiles.support.rows.map((row) => [row.cardsRecovered, row.recoverAssist])).toEqual([
      [2, 0],
      [0, 0],
      [2, 0],
      [0, 2]
    ])
    expect(tiles.team).toMatchObject({ availability: 'ok', party: 0.8, judged: 5, pending: 2 })
    expect(
      tiles.team.rows.map((row) => [row.id, row.teamwork, row.selfishTurns, row.heldBack])
    ).toEqual([
      ['BerserkerID', 0.75, 1, 1],
      ['SawbonesID', null, 0, 0]
    ])
    expect(tiles.team.rows[1].helped).toEqual({
      healingGiven: 12,
      shieldAssist: 3,
      damageAssist: 5,
      healAssist: 6,
      cleanseAssist: 1,
      recoverAssist: 2,
      controlledDamage: 0,
      killsBeforeAct: 0
    })
    expect(tiles.team.evidence[0]).toMatchObject({
      kind: 'no-target',
      round: 4,
      actor: 'BerserkerID',
      other: 'SawbonesID'
    })
    expect(tiles.team.turns[0]).toMatchObject({
      selfish: true,
      gain: 1.5,
      cost: 3,
      ownGain: 6,
      aimMatched: false
    })
    expect(tiles.team.turns[1]).toMatchObject({ selfish: false, ownGain: 0, aimMatched: true })
    expect(tiles.pace.rows[1]).toMatchObject({ longResting: true, xpPerRound: null })
    expect(tiles.pace.rows[0].recovery).toEqual({ card: 'Reviving Ether', turns: 21 })
    expect(tiles.pace.rows[1].recovery).toBeNull()
    expect(tiles.deck.rows[0].odds[0].normal).toEqual({ average: 3.125, chanceOfZero: 0.0625 })
    expect(tiles.deck.rows[1]).toMatchObject({ hidden: true, odds: [] })
  })

  it('reads the review tile: each moment with both plays, its verdict and rank, and the scenario line', () => {
    const parsed = parseHostLine(fixture('state'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { review } = parsed.message.tiles
    expect(review).toMatchObject({ availability: 'ok', pending: 1 })
    expect(review.line).toEqual({
      moments: 3,
      asAdvised: 1,
      adviceBetter: 1,
      yoursBetter: 0,
      unweighed: 1,
      gap: 1.25,
      largestGap: 1.25,
      largestRound: 5,
      predicted: { damage: 5.4, kills: 1.2, healing: 0, taken: 2.1 },
      actual: { damage: 7, kills: 1, healing: 0, taken: 3 }
    })
    const [turn, unweighed, rest] = review.rows
    expect(turn.predicted).toEqual({ damage: 5.4, kills: 1.2, healing: 0, taken: 2.1 })
    expect(turn.actual).toEqual({ damage: 7, kills: 1, healing: 0, taken: 3 })
    expect([unweighed.predicted, unweighed.actual]).toEqual([null, null])
    expect(turn).toMatchObject({
      round: 5,
      kind: 'turn',
      verdict: 'advice',
      gap: 1.25,
      rank: 3,
      of: 6
    })
    expect(turn.advised.cards.map((card) => [card.cardId, card.slot, card.loses])).toEqual([
      [41, 'top', false],
      [42, 'bottom', true]
    ])
    expect(turn.played?.title).toBe('Blood Pact top, then Reckless Offensive bottom')
    expect(unweighed).toMatchObject({ kind: 'choice', verdict: 'unweighed', rank: 0, played: null })
    expect(unweighed.advised.lead).toEqual({ cardId: 41, initiative: 22 })
    expect(rest.advised).toMatchObject({ rest: 'long', cards: [], lead: null })
  })

  it('reads a review from a host that sends no figures as figures not known', () => {
    const state = JSON.parse(fixture('state')) as {
      tiles: { review: { rows: Record<string, unknown>[]; line: Record<string, unknown> } }
    }
    for (const row of state.tiles.review.rows) {
      delete row.predicted
      delete row.actual
    }
    delete state.tiles.review.line.predicted
    delete state.tiles.review.line.actual

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { review } = parsed.message.tiles
    expect(review.rows.map((row) => [row.predicted, row.actual])).toEqual([
      [null, null],
      [null, null],
      [null, null]
    ])
    expect([review.line?.predicted, review.line?.actual]).toEqual([null, null])
  })

  it('reads a state from a host that has no review as nothing judged yet', () => {
    const state = JSON.parse(fixture('state')) as { tiles: Record<string, unknown> }
    delete state.tiles.review

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.tiles.review).toEqual({
      availability: 'ok',
      rows: [],
      line: null,
      pending: 0
    })
  })

  it('reads the goal tile: a group for each objective, its columns with their units, and a cell for each', () => {
    const parsed = parseHostLine(fixture('state'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { goal } = parsed.message.tiles
    expect(goal.availability).toBe('ok')
    const [reach, kill] = goal.groups
    expect(reach).toMatchObject({ kind: 'reach', title: 'Get to the goal' })
    expect(reach.note).toContain('2 of 4 at the goal.')
    expect(reach.columns.map((column) => [column.key, column.unit])).toEqual([
      ['gained', 'signed'],
      ['togo', 'count'],
      ['round', 'round']
    ])
    expect(reach.rows.map((row) => row.cells)).toEqual([
      [6, 0, 4],
      [-1, 3, null]
    ])
    expect(kill).toMatchObject({ kind: 'kill', note: '37% of the enemies killed.' })
    expect(kill.rows[1]).toMatchObject({
      id: 'BeastTyrantBearID',
      isSummon: true,
      cells: [0.1, 1, 2]
    })
  })

  it('reads the key moments tile: the biggest three, the newest, every moment, and the win chance by round', () => {
    const parsed = parseHostLine(fixture('state'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { moments } = parsed.message.tiles
    expect(moments.availability).toBe('ok')
    expect(moments.top.map((row) => [row.kind, row.round, row.size, row.unit])).toEqual([
      ['kept-in', 4, 31.5, 'points'],
      ['kill', 5, 12, 'points'],
      ['shield', 3, 6, 'health']
    ])
    expect(moments.newest).toMatchObject({ kind: 'kill', classId: 'BerserkerID' })
    expect(moments.all.map((row) => row.round)).toEqual([3, 4, 5, 5])
    expect(moments.all[3]).toMatchObject({ kind: 'swing', classId: null })
    expect(moments.series).toEqual([
      { round: 3, chance: 0.4 },
      { round: 4, chance: 0.45 },
      { round: 5, chance: 0.45 },
      { round: 6, chance: 0.61 }
    ])
  })

  it('reads a state from a host that has no key moments as none yet', () => {
    const state = JSON.parse(fixture('state')) as { tiles: Record<string, unknown> }
    delete state.tiles.moments

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.tiles.moments).toEqual({
      availability: 'ok',
      top: [],
      newest: null,
      all: [],
      series: []
    })
  })

  it('reads the records tile: each character’s figures with the best of the campaign, the best of the scenario and whether it is new', () => {
    const parsed = parseHostLine(fixture('state'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { records } = parsed.message.tiles
    expect(records).toMatchObject({ availability: 'ok', campaignKnown: true, played: 3 })
    const [berserker] = records.characters
    expect(berserker).toMatchObject({ classId: 'BerserkerID', name: 'Berserker' })
    expect(berserker.figures[0]).toEqual({
      stat: 'damage',
      now: 21,
      best: 18,
      bestScenario: 'scenario-3',
      bestHere: 15,
      isNew: true
    })
    expect(berserker.figures[1]).toMatchObject({ stat: 'kills', bestHere: null, isNew: false })
    expect(berserker.figures[2]).toMatchObject({ stat: 'xp', best: null, bestScenario: null })
  })

  it('reads a team tile from a host before the judged turns as nothing pending, no own gain and every aim matched', () => {
    const older = JSON.parse(fixture('state')) as {
      tiles: { team: { pending?: number; turns: Record<string, unknown>[] } }
    }
    delete older.tiles.team.pending
    for (const turn of older.tiles.team.turns) {
      delete turn.ownGain
      delete turn.aimMatched
    }

    const parsed = parseHostLine(JSON.stringify(older))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    const { team } = parsed.message.tiles
    expect(team.pending).toBe(0)
    expect(team.turns.map((turn) => [turn.ownGain, turn.aimMatched])).toEqual([
      [0, true],
      [0, true]
    ])
  })

  it('reads a state from a host before the sharing fields as sharing unknown and every character yours', () => {
    const state = JSON.parse(fixture('state')) as {
      scenario: Record<string, unknown>
      tiles: {
        deck: { rows: Record<string, unknown>[] }
        cards: { characters: Record<string, unknown>[] }
      }
    }
    delete state.scenario.sharing
    for (const row of state.tiles.deck.rows) delete row.yours
    for (const character of state.tiles.cards.characters) delete character.yours

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.scenario.sharing).toBeNull()
    expect(parsed.message.tiles.deck.rows.every((row) => row.yours)).toBe(true)
    expect(parsed.message.tiles.cards.characters.every((character) => character.yours)).toBe(true)
  })

  it('reads a state from a host that has no records as records off', () => {
    const state = JSON.parse(fixture('state')) as { tiles: Record<string, unknown> }
    delete state.tiles.records

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.tiles.records).toEqual({
      availability: 'off',
      campaignKnown: false,
      played: 0,
      characters: []
    })
  })

  it('reads a state from a host that has no goal figures as nothing to show yet', () => {
    const state = JSON.parse(fixture('state')) as { tiles: Record<string, unknown> }
    delete state.tiles.goal

    const parsed = parseHostLine(JSON.stringify(state))

    if (parsed.kind !== 'message' || parsed.message.type !== 'state') throw new Error('not a state')
    expect(parsed.message.tiles.goal).toEqual({ availability: 'no-live', groups: [] })
  })

  it('says a review row with a verdict it does not know is invalid, so a wrong verdict is never drawn as a right one', () => {
    const state = JSON.parse(fixture('state')) as {
      tiles: { review: { rows: { verdict: string }[] } }
    }
    state.tiles.review.rows[0].verdict = 'better'

    expect(parseHostLine(JSON.stringify(state)).kind).toBe('invalid')
  })

  it('reads a catalogue: classes, cards, and each half as rows of text, icon and amount segments', () => {
    const parsed = parseHostLine(fixture('catalogue'))

    if (parsed.kind !== 'message' || parsed.message.type !== 'catalogue')
      throw new Error('not a catalogue')
    const [beastTyrant] = parsed.message.classes
    expect(beastTyrant).toMatchObject({ classId: 'BeastTyrantID', name: 'Beast Tyrant' })
    const [charge, bloodHunger] = beastTyrant.cards
    expect(charge).toMatchObject({ id: 1, name: 'Charge', level: '1', initiative: 41 })
    expect(charge.top).toMatchObject({ pile: 'discard', persistent: false, round: false })
    expect(charge.top.rows[0]).toEqual([
      { t: 'text', v: 'Attack' },
      { t: 'icon', v: 'Attack' },
      { t: 'amount', v: '2' }
    ])
    expect(charge.top.rows[1][2]).toEqual({ t: 'amount', v: '?' })
    expect(charge.bottom).toMatchObject({ pile: 'lost', xp: 2 })
    expect(bloodHunger.top).toMatchObject({ pile: 'lost', persistent: true, tracker: 5 })
    expect(bloodHunger.top.rows[0][0].v).toContain("bear's next five attacks")
    expect(bloodHunger.bottom).toMatchObject({ round: true, xp: 1 })
  })

  it('reads a segment kind it does not know as text, so a newer host never costs the whole catalogue', () => {
    const line = JSON.parse(fixture('catalogue')) as {
      classes: { cards: { top: { rows: { t: string; v: string }[][] } }[] }[]
    }
    line.classes[0].cards[0].top.rows[0][0].t = 'sparkle'

    const parsed = parseHostLine(JSON.stringify(line))

    if (parsed.kind !== 'message' || parsed.message.type !== 'catalogue')
      throw new Error('not a catalogue')
    expect(parsed.message.classes[0].cards[0].top.rows[0][0]).toEqual({ t: 'text', v: 'Attack' })
  })

  it('says a catalogue with a card that has no halves is invalid', () => {
    const line = JSON.parse(fixture('catalogue')) as { classes: { cards: object[] }[] }
    line.classes[0].cards = [{ id: 1, name: 'Charge', level: '1', initiative: 41 }]

    expect(parseHostLine(JSON.stringify(line)).kind).toBe('invalid')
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
