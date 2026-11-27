import { z } from 'zod'

/**
 * The host's side of protocol v1 (docs/overlay-protocol.md), as zod schemas. They mirror the C# records in
 * src/GhCoach.Host/Protocol, and the golden files in tests/fixtures/protocol keep the two in step. Unknown fields are dropped
 * (zod's default) and unknown message types are ignored, as the protocol asks; a known message with a wrong shape is invalid.
 */

const count = z.number().int()
/** A fraction from 0 to 1, or null when there is nothing to divide yet. */
const ratio = z.number().nullable()

const oddsPoint = z.object({ average: z.number(), chanceOfZero: z.number() })

const helloSchema = z.object({
  v: z.literal(1),
  type: z.literal('hello'),
  host: z.string(),
  mode: z.enum(['live', 'replay'])
})

const statusSchema = z.object({
  v: z.literal(1),
  type: z.literal('status'),
  journal: z
    .object({
      file: z.string(),
      lines: count,
      badLines: count,
      lagMs: count.nullable()
    })
    .nullable(),
  rules: z.object({ state: z.enum(['loading', 'loaded', 'missing', 'failed']), issues: count }),
  error: z.object({ code: z.string(), message: z.string() }).nullable()
})

const scenarioSchema = z.object({
  segment: count,
  round: count,
  phase: z.string().nullable(),
  resumedAtRound: count.nullable(),
  finished: z.boolean()
})

const boardTileSchema = z.object({
  hasLive: z.boolean(),
  monsters: z.array(z.object({ faction: z.string(), count, health: count })),
  strongElements: z.array(z.string()),
  waningElements: z.array(z.string())
})

const damageTileSchema = z.object({
  rows: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      isSummon: z.boolean(),
      effectiveDamage: count,
      overkill: count,
      overkillShare: ratio,
      kills: count,
      killsBeforeAct: count,
      killsBeforeActShare: ratio,
      conversion: ratio,
      luck: z.number().nullable(),
      luckAttacks: count,
      damageAssist: count
    })
  ),
  firstRound: count,
  byRound: z.array(count)
})

const supportTileSchema = z.object({
  rows: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      isSummon: z.boolean(),
      damageShielded: count,
      healingLanded: count,
      wastedHeals: count,
      cleanses: count,
      tankShareHits: ratio,
      tankShareDamage: ratio,
      tankDamage: count,
      shieldAssist: count,
      healAssist: count,
      cleanseAssist: count
    })
  )
})

const paceTileSchema = z.object({
  rows: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      hand: count,
      discard: count,
      lost: count,
      turnsLeft: count,
      lostCardCost: count,
      longResting: z.boolean(),
      damageNegated: count,
      xp: count,
      xpPerRound: ratio,
      active: count,
      activeLost: count,
      activeBack: count,
      activeBurnt: count
    })
  )
})

const deckTileSchema = z.object({
  availability: z.string(),
  asOfPhase: z.string().nullable(),
  rows: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      hidden: z.boolean(),
      cardsLeft: count,
      doubleLeft: count,
      nullLeft: count,
      bless: count,
      curse: count,
      shufflePending: z.boolean(),
      unknownCards: count,
      afterReshuffle: z.boolean(),
      odds: z.array(
        z.object({
          baseAttack: count,
          normal: oddsPoint,
          advantage: oddsPoint,
          disadvantage: oddsPoint
        })
      )
    })
  )
})

const threatTileSchema = z.object({
  availability: z.string(),
  round: count,
  acting: count,
  modelledShare: z.number(),
  rows: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      isSummon: z.boolean(),
      health: count,
      expected: z.number(),
      chanceHit: z.number(),
      chanceDown: z.number(),
      sources: z.array(z.object({ id: z.string(), name: z.string(), expected: z.number() }))
    })
  )
})

const winTileSchema = z.object({
  availability: z.string(),
  round: count,
  chance: ratio,
  result: z.string().nullable(),
  objectivesKnown: z.boolean(),
  firstRound: count,
  byRound: z.array(z.number()),
  objectives: z.array(
    z.object({
      type: z.string(),
      result: z.string(),
      complete: z.boolean(),
      optional: z.boolean(),
      progress: ratio,
      detail: z.string().nullable(),
      modelled: z.boolean()
    })
  ),
  drivers: z
    .object({
      damageNeeded: z.number().nullable(),
      roundsToSurvive: z.number().nullable(),
      partyDamagePerRound: z.number(),
      roundsNeeded: z.number().nullable(),
      roundsLeft: z.number(),
      limitKind: z.string(),
      limitedById: z.string().nullable(),
      limitedByName: z.string().nullable()
    })
    .nullable()
})

const halfSchema = z.object({
  damage: z.number(),
  heal: z.number(),
  shield: z.number(),
  retaliate: z.number(),
  move: count,
  lostTurns: count,
  pile: z.string(),
  unpriced: z.array(z.string())
})

const cardsTileSchema = z.object({
  availability: z.string(),
  characters: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      hidden: z.boolean(),
      deckKnown: z.boolean(),
      unknownCards: count,
      cards: z.array(
        z.object({
          id: count,
          name: z.string(),
          initiative: count,
          inRound: z.boolean(),
          top: halfSchema,
          bottom: halfSchema
        })
      )
    })
  )
})

const tilesSchema = z.object({
  board: boardTileSchema,
  damage: damageTileSchema,
  support: supportTileSchema,
  pace: paceTileSchema,
  deck: deckTileSchema,
  threat: threatTileSchema,
  win: winTileSchema,
  cards: cardsTileSchema
})

const stateSchema = z.object({
  v: z.literal(1),
  type: z.literal('state'),
  seq: count,
  scenario: scenarioSchema,
  tiles: tilesSchema
})

const pongSchema = z.object({ v: z.literal(1), type: z.literal('pong'), id: count })

const advicePlaySchema = z.object({
  title: z.string(),
  steps: z.array(z.string()),
  damage: z.number(),
  kills: z.number(),
  healing: z.number(),
  damageTaken: z.number(),
  // A host from before the next round was priced does not send it, and nothing was worth anything then.
  nextRound: z.number().default(0),
  staminaTurns: count,
  score: z.number(),
  why: z.string()
})

const adviceCharacterSchema = z.object({
  classId: z.string(),
  name: z.string(),
  mode: z.enum(['selection', 'turn']),
  unavailable: z.string().nullable(),
  weighed: count,
  possible: count,
  complete: z.boolean(),
  notPriced: z.array(z.string()),
  plays: z.array(advicePlaySchema)
})

const adviceBodySchema = z.object({
  round: count,
  phase: z.string().nullable(),
  provisional: z.boolean(),
  note: z.string().nullable(),
  millis: count,
  characters: z.array(adviceCharacterSchema)
})

/**
 * The answer to an `ask` (docs/overlay-protocol.md). `status` is `answer` or the reason there is none; it is not an enum on purpose, so a
 * newer host that can say more than this overlay knows still gets its `message` shown instead of the whole line being dropped.
 */
const adviceSchema = z.object({
  v: z.literal(1),
  type: z.literal('advice'),
  id: count,
  status: z.string(),
  message: z.string().nullable(),
  advice: adviceBodySchema.nullable()
})

const SCHEMAS = {
  hello: helloSchema,
  status: statusSchema,
  state: stateSchema,
  pong: pongSchema,
  advice: adviceSchema
} as const

export type HelloMessage = z.infer<typeof helloSchema>
export type StatusMessage = z.infer<typeof statusSchema>
export type StateMessage = z.infer<typeof stateSchema>
export type PongMessage = z.infer<typeof pongSchema>
export type AdviceMessage = z.infer<typeof adviceSchema>
export type HostMessage = HelloMessage | StatusMessage | StateMessage | PongMessage | AdviceMessage

export type TileSet = StateMessage['tiles']
export type ScenarioInfo = StateMessage['scenario']
export type Advice = z.infer<typeof adviceBodySchema>
export type AdviceCharacter = Advice['characters'][number]
export type AdvicePlay = AdviceCharacter['plays'][number]

/** Exposed so the preload bridge can check what main pushes to the page. */
export const stateMessageSchema = stateSchema
export const statusMessageSchema = statusSchema
export const adviceMessageSchema = adviceSchema

export type ParsedHostLine =
  | { kind: 'message'; message: HostMessage }
  | { kind: 'ignored'; type: string }
  | { kind: 'invalid'; reason: string }

const MAX_REASON = 200

/** Turns one line of the host's stdout into a message, or says why it can't be one. Never throws. */
export function parseHostLine(line: string): ParsedHostLine {
  let value: unknown
  try {
    value = JSON.parse(line)
  } catch {
    return invalid('not JSON')
  }
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return invalid('not a JSON object')
  }
  const { v, type } = value as { v?: unknown; type?: unknown }
  if (v !== 1) return invalid('unsupported protocol version')
  if (typeof type !== 'string') return invalid('no message type')
  if (!Object.hasOwn(SCHEMAS, type)) return { kind: 'ignored', type: clip(type) }

  const result = SCHEMAS[type as keyof typeof SCHEMAS].safeParse(value)
  if (!result.success) {
    const issue = result.error.issues[0]
    return invalid(`${clip(type)}: ${issue.path.join('.') || 'message'} ${issue.message}`)
  }
  return { kind: 'message', message: result.data as HostMessage }
}

function invalid(reason: string): ParsedHostLine {
  return { kind: 'invalid', reason }
}

function clip(text: string): string {
  return text.length > MAX_REASON ? `${text.slice(0, MAX_REASON)}…` : text
}
