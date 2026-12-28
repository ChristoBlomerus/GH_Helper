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
  finished: z.boolean(),
  /** Whose cards the plugin listed on the latest live line: `yours`, `all` or `none`; null from a host or plugin that says nothing. */
  sharing: z.string().nullable().default(null)
})

const boardTileSchema = z.object({
  hasLive: z.boolean(),
  monsters: z.array(z.object({ faction: z.string(), count, health: count })),
  strongElements: z.array(z.string()),
  waningElements: z.array(z.string())
})

/** One applier's Poison or Wound over a scenario: how often it was put on, for how many rounds, and the damage it did. */
const conditionRowSchema = z.object({
  id: z.string(),
  name: z.string(),
  isSummon: z.boolean(),
  condition: z.string(),
  putOn: count,
  roundsActive: count,
  damage: count,
  perRound: z.number().nullable(),
  cured: count
})

/**
 * The character a Damage or Support row sits under (a summon, or a monster the character controlled); null on a character's own row, on a
 * total, and on a summon with no known owner (§4n).
 */
const ownerSchema = z.string().nullable().default(null)

/** What a Damage or Support row is: a total is the sum of a character and everything under it, with the character's id. */
const rowKindSchema = z.enum(['character', 'summon', 'controlled', 'total']).default('character')

export type RowKind = z.infer<typeof rowKindSchema>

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
      damageAssist: count,
      owner: ownerSchema,
      kind: rowKindSchema
    })
  ),
  firstRound: count,
  byRound: z.array(count),
  /** What the party's Poison and Wound did to monsters, by who put them on (§4i). */
  conditions: z.array(conditionRowSchema).default([]),
  /** What the monsters' Poison and Wound did to the party's side, by monster kind. */
  taken: z.array(conditionRowSchema).default([])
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
      cleanseAssist: count,
      owner: ownerSchema,
      kind: rowKindSchema,
      /** Cards that came back to the character's hand (§4o), and cards others got back with its cards. */
      cardsRecovered: count.default(0),
      recoverAssist: count.default(0)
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
      activeBurnt: count,
      /** The turns the cards pay for if a card that brings lost cards back is played for it; null when there is none to play. */
      recovery: z.object({ card: z.string(), turns: count }).nullable().default(null)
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
      /** The character is yours for the advice; false for an ally's. A host from before the field sends none: yours. */
      yours: z.boolean().default(true),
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
    .nullable(),
  /** Why the chance is what it is, in three short lines (§4h); null when there is none to explain. */
  why: z
    .object({
      need: z.string(),
      ends: z.string(),
      change: z.string().nullable()
    })
    .nullable()
    .default(null),
  /** What would raise the chance and by how much, best first (§4h). */
  levers: z.array(z.object({ text: z.string(), gain: z.number() })).default([])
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

/** Where a character's card is, in the order the Cards tile lists them: the first two can still be played this round. */
export const CARD_PILES = ['round', 'hand', 'discard', 'board', 'lost'] as const
export type CardPile = (typeof CARD_PILES)[number]

const cardsTileSchema = z.object({
  availability: z.string(),
  characters: z.array(
    z.object({
      id: z.string(),
      name: z.string(),
      hidden: z.boolean(),
      /** The character is yours for the advice; false for an ally's. A host from before the field sends none: yours. */
      yours: z.boolean().default(true),
      deckKnown: z.boolean(),
      unknownCards: count,
      cards: z.array(
        z
          .object({
            id: count,
            name: z.string(),
            initiative: count,
            inRound: z.boolean(),
            // Where the card is (docs/phase-4-plan.md §4d D6). A host from before it sends the cards in hand and chosen for the round only.
            pile: z.enum(CARD_PILES).nullish().catch(null),
            top: halfSchema,
            bottom: halfSchema
          })
          .transform((card) => ({
            ...card,
            pile: card.pile ?? (card.inRound ? ('round' as const) : ('hand' as const))
          }))
      )
    })
  )
})

/** One half of a play: which card, which half of it, and how it is played. The card itself is drawn from the catalogue. */
const playCardSchema = z.object({
  cardId: count,
  slot: z.enum(['top', 'bottom']),
  /** 1 for the half played first, 2 for the second. */
  order: count,
  isDefault: z.boolean(),
  loses: z.boolean(),
  item: z.string().nullable()
})

/**
 * What a play uses (docs/phase-4-plan.md §4e): its halves in the order played, the card it leads with, and whether it is a rest. A host
 * from before they were sent gives none of them, and the overlay reads that as no cards, no lead and no rest.
 */
const playCardFields = {
  cards: z
    .array(playCardSchema)
    .nullish()
    .transform((cards) => cards ?? []),
  lead: z
    .object({ cardId: count, initiative: count })
    .nullish()
    .transform((lead) => lead ?? null),
  rest: z
    .string()
    .nullish()
    .transform((rest) => rest ?? null)
}

/** What the advisor said at a moment, or what was played: a play drawn the way What next? draws one (docs/phase-4-plan.md §4f). */
const reviewPlaySchema = z.object({ title: z.string(), ...playCardFields, score: z.number() })

export const REVIEW_KINDS = ['choice', 'turn'] as const
export type ReviewKind = (typeof REVIEW_KINDS)[number]

/** `same` (within the tolerance), `advice` (the advice scored higher), `yours` (what was played did), `unweighed` (the advisor never ranked it). */
export const REVIEW_VERDICTS = ['same', 'advice', 'yours', 'unweighed'] as const
export type ReviewVerdict = (typeof REVIEW_VERDICTS)[number]

/**
 * What a turn was expected to do, or did (docs/phase-4-plan.md §4f decision 4): effective damage, kills, health healed, and the damage the
 * party took from the monsters after the turn. A host from before them sends none, and the overlay reads that as not known.
 */
const reviewResultsSchema = z
  .object({ damage: z.number(), kills: z.number(), healing: z.number(), taken: z.number() })
  .nullish()
  .transform((results) => results ?? null)

const reviewTileSchema = z.object({
  availability: z.string(),
  /** Every moment judged so far, the latest round first. */
  rows: z.array(
    z.object({
      round: count,
      classId: z.string(),
      name: z.string(),
      kind: z.enum(REVIEW_KINDS),
      verdict: z.enum(REVIEW_VERDICTS),
      /** The advice's score less what was played's, in health. */
      gap: z.number(),
      /** Where the advisor ranked what was played (1 is the best); 0 when it did not. */
      rank: count,
      of: count,
      advised: reviewPlaySchema,
      played: reviewPlaySchema.nullable(),
      /** What the play was expected to do; null when it was not weighed, or is a long rest. */
      predicted: reviewResultsSchema,
      /** What the character did from its turn to the end of the round; null when it had no turn. */
      actual: reviewResultsSchema
    })
  ),
  line: z
    .object({
      moments: count,
      asAdvised: count,
      adviceBetter: count,
      yoursBetter: count,
      unweighed: count,
      gap: z.number(),
      largestGap: z.number(),
      largestRound: count,
      /** What your turns were expected to do, summed over the turns that have both figures, and what they did. */
      predicted: reviewResultsSchema,
      actual: reviewResultsSchema
    })
    .nullable(),
  /** Moments the journal has shown that are not judged yet. */
  pending: count
})

/** How a goal figure is written: `signed` keeps its sign, `percent` is a fraction from 0 to 1, `round` a round number. Any other unit is a plain count. */
export const GOAL_UNITS = ['count', 'signed', 'percent', 'round'] as const
export type GoalUnit = (typeof GOAL_UNITS)[number]

/** The figures for the scenario's own goal (docs/phase-4-review-plan.md §4j): a group for each kind of win objective, a row for each character. */
const goalTileSchema = z.object({
  /** `ok`, `no-live` (no live line yet) or `no-goal` (nothing here has figures for the scenario's goals). */
  availability: z.string(),
  groups: z.array(
    z.object({
      /** `reach`, `kill`, `loot` or `survive`. */
      kind: z.string(),
      title: z.string(),
      /** How far the objective has got, or what the figures do not cover. */
      note: z.string().nullable(),
      columns: z.array(z.object({ key: z.string(), label: z.string(), unit: z.string() })),
      rows: z.array(
        z.object({
          id: z.string(),
          name: z.string(),
          isSummon: z.boolean(),
          /** In the order of the columns; null is "not known" or "never". */
          cells: z.array(z.number().nullable())
        })
      )
    })
  )
})

const momentRowSchema = z.object({
  /** `kept-in`, `kill`, `shield`, `cards`, `exhaustion` or `swing`. */
  kind: z.string(),
  round: count,
  /** The moment in a sentence, with names. */
  text: z.string(),
  /** How big it was, in `unit`. */
  size: z.number(),
  /** `points` of win chance, or `health` where the chance has no model. */
  unit: z.string(),
  /** The character it is credited to; null for a round swing. */
  classId: z.string().nullable()
})

/** The moments that made a difference the stats do not show (docs/phase-4-review-plan.md §4k). */
const momentsTileSchema = z.object({
  /** `ok`, or the rules state that stops the sizing in win chance (`loading`, `missing`, `failed`). */
  availability: z.string(),
  /** The biggest three, those sized in win chance first. */
  top: z.array(momentRowSchema),
  /** The latest moment while it is from the round under way or the one before; null otherwise. */
  newest: momentRowSchema.nullable(),
  /** Every moment, in order of round. */
  all: z.array(momentRowSchema),
  /** The win chance (0 to 1; null when the goal has no model) at the start of each round. */
  series: z.array(z.object({ round: count, chance: z.number().nullable() }))
})

const recordFigureSchema = z.object({
  /** `damage`, `kills`, `killsBeforeAct`, `biggestHit`, `damageInRound`, `healing`, `shielded`, `assists`, `conditionDamage`, `damageTaken` or `xp`. */
  stat: z.string(),
  /** This scenario's figure so far. */
  now: count,
  /** The best of any finished scenario of the campaign; null when the character has none. */
  best: count.nullable(),
  /** The scenario that best was set in. */
  bestScenario: z.string().nullable(),
  /** The best of an earlier finish of this same scenario; null when there is none. */
  bestHere: count.nullable(),
  /** `now` beats `best`, so there was a best to beat. */
  isNew: z.boolean()
})

/** How each character is doing against its own bests in this campaign (docs/phase-4-review-plan.md §4l). */
const recordsTileSchema = z.object({
  /** `ok`, or `off` (the host was given no records folder). */
  availability: z.string(),
  /** False when the journal names no campaign: its scenarios are kept together as "No campaign", apart from every named one. */
  campaignKnown: z.boolean(),
  /** How many scenarios of the campaign have finished and are in the records. */
  played: count,
  characters: z.array(
    z.object({ classId: z.string(), name: z.string(), figures: z.array(recordFigureSchema) })
  )
})

/** What a character did for the others, each in its own unit (they are not added together). */
const teamHelpedSchema = z.object({
  healingGiven: count,
  shieldAssist: count,
  damageAssist: count,
  healAssist: count,
  cleanseAssist: count,
  recoverAssist: count,
  controlledDamage: count,
  killsBeforeAct: count
})

const teamRowSchema = z.object({
  id: z.string(),
  name: z.string(),
  /** The character's own score, 0 to 1; null while none of its turns has been judged. */
  teamwork: ratio,
  judgedTurns: count,
  selfishTurns: count,
  helped: teamHelpedSchema,
  /** How many times the journal shows it may have left an ally unable to do something. */
  heldBack: count,
  /** The sentence for its costliest selfish turn; null when it has none. */
  worstSelfish: z.string().nullable()
})

const teamLineSchema = z.object({
  kind: z.string(),
  round: count,
  actor: z.string(),
  other: z.string(),
  text: z.string()
})

const teamTurnSchema = z.object({
  round: count,
  id: z.string(),
  name: z.string(),
  played: z.string(),
  bestForTeam: z.string(),
  gain: z.number(),
  cost: z.number(),
  selfish: z.boolean(),
  /** What the turn gave the character's own figures against the team's best turn, in health; below 0 when it gave less. */
  ownGain: z.number().default(0),
  /** False when the turn's aim was not found in the journal, so the best turn with the same cards was judged in its place. */
  aimMatched: z.boolean().default(true)
})

/** How the party played together: what each did for the others, and what the journal shows one may have left another unable to do (docs/phase-4-play-plan.md §4p). */
const teamTileSchema = z.object({
  availability: z.string(),
  /** The party's teamwork, 0 to 1; null until a turn has been judged. */
  party: ratio,
  judged: count,
  rows: z.array(teamRowSchema),
  evidence: z.array(teamLineSchema),
  turns: z.array(teamTurnSchema),
  /** How many turns are known and not judged yet. */
  pending: count.default(0)
})

const tilesSchema = z.object({
  board: boardTileSchema,
  damage: damageTileSchema,
  support: supportTileSchema,
  pace: paceTileSchema,
  deck: deckTileSchema,
  threat: threatTileSchema,
  win: winTileSchema,
  cards: cardsTileSchema,
  // A host from before the review sends none, and the overlay reads that as nothing judged.
  review: reviewTileSchema.default({ availability: 'ok', rows: [], line: null, pending: 0 }),
  // A host from before the goal figures sends none, and the overlay reads that as nothing to show yet.
  goal: goalTileSchema.default({ availability: 'no-live', groups: [] }),
  // A host from before the key moments sends none, and the overlay reads that as no moments yet.
  moments: momentsTileSchema.default({
    availability: 'ok',
    top: [],
    newest: null,
    all: [],
    series: []
  }),
  // A host from before the records sends none, and the overlay reads that as records off.
  records: recordsTileSchema.default({
    availability: 'off',
    campaignKnown: false,
    played: 0,
    characters: []
  }),
  // A host from before the team tile sends none, and the overlay reads that as nothing found yet.
  team: teamTileSchema.default({
    availability: 'ok',
    party: null,
    judged: 0,
    rows: [],
    evidence: [],
    turns: [],
    pending: 0
  })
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
  ...playCardFields,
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
  why: z.string(),
  // The walk to a goal hex, a door or loot; a host from before it was priced sends neither.
  progress: z.number().int().default(0),
  opensDoor: z.boolean().default(false)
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
  characters: z.array(adviceCharacterSchema),
  // A `plan` with the same id comes after this answer; a host from before the party plan does not send it.
  planFollows: z.boolean().default(false)
})

export const planBodySchema = z.object({
  mode: z.enum(['selection', 'turn']),
  summary: z.string(),
  value: z.number(),
  ownValue: z.number(),
  timedOut: z.boolean(),
  millis: count,
  characters: z.array(
    z.object({
      classId: z.string(),
      name: z.string(),
      changed: z.boolean(),
      title: z.string(),
      steps: z.array(z.string()),
      // Another player's character (docs/phase-4-plan.md §4d D2), and whether it has chosen its cards already. A host from before
      // them sends neither, which reads as your own character.
      ally: z
        .boolean()
        .nullish()
        .transform((ally) => ally ?? false),
      fixed: z
        .boolean()
        .nullish()
        .transform((fixed) => fixed ?? false),
      ...playCardFields
    })
  )
})

/** The party's plan for an `ask`, after its `advice`; `plan` is null when there turned out to be none. */
const planSchema = z.object({
  v: z.literal(1),
  type: z.literal('plan'),
  id: count,
  plan: planBodySchema.nullable()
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

/** One piece of a row on a card: words, an icon named as the game names its sprite, or a number (`?` when the host could not find it). */
const catalogueSegmentSchema = z.object({
  // A kind this overlay does not know is drawn as text, so a newer host never costs the whole catalogue.
  t: z.enum(['text', 'icon', 'amount']).catch('text'),
  v: z.string()
})

const catalogueHalfSchema = z.object({
  /** Where the card goes after this half: `discard`, `lost` or `permanently-lost`. */
  pile: z.string(),
  persistent: z.boolean(),
  round: z.boolean(),
  xp: count,
  tracker: count,
  rows: z.array(z.array(catalogueSegmentSchema))
})

const catalogueCardSchema = z.object({
  id: count,
  name: z.string(),
  level: z.string(),
  initiative: count,
  top: catalogueHalfSchema,
  bottom: catalogueHalfSchema
})

/**
 * Every ability card of the party's classes (docs/phase-4-plan.md §4d D5), so any card the advice names can be drawn. It comes when the
 * rules have loaded and the party is known, and again when either changes; the latest one is kept for a page that loads later.
 */
const catalogueSchema = z.object({
  v: z.literal(1),
  type: z.literal('catalogue'),
  classes: z.array(
    z.object({ classId: z.string(), name: z.string(), cards: z.array(catalogueCardSchema) })
  )
})

const SCHEMAS = {
  hello: helloSchema,
  status: statusSchema,
  state: stateSchema,
  pong: pongSchema,
  advice: adviceSchema,
  plan: planSchema,
  catalogue: catalogueSchema
} as const

export type HelloMessage = z.infer<typeof helloSchema>
export type StatusMessage = z.infer<typeof statusSchema>
export type StateMessage = z.infer<typeof stateSchema>
export type PongMessage = z.infer<typeof pongSchema>
export type AdviceMessage = z.infer<typeof adviceSchema>
export type PlanMessage = z.infer<typeof planSchema>
export type CatalogueMessage = z.infer<typeof catalogueSchema>
export type CatalogueClass = CatalogueMessage['classes'][number]
export type CatalogueCard = CatalogueClass['cards'][number]
export type CatalogueHalf = CatalogueCard['top']
export type CatalogueSegment = CatalogueHalf['rows'][number][number]
export type HostMessage =
  | HelloMessage
  | StatusMessage
  | StateMessage
  | PongMessage
  | AdviceMessage
  | PlanMessage
  | CatalogueMessage

export type TileSet = StateMessage['tiles']
export type ScenarioInfo = StateMessage['scenario']
export type Advice = z.infer<typeof adviceBodySchema>
export type AdviceCharacter = Advice['characters'][number]
export type AdvicePlay = AdviceCharacter['plays'][number]
export type PlayCard = AdvicePlay['cards'][number]
export type PlayLead = NonNullable<AdvicePlay['lead']>
export type Plan = z.infer<typeof planBodySchema>

/** Exposed so the preload bridge can check what main pushes to the page. */
export const stateMessageSchema = stateSchema
export const statusMessageSchema = statusSchema
export const adviceMessageSchema = adviceSchema
export const catalogueMessageSchema = catalogueSchema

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
