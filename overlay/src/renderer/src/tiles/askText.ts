import type {
  Advice,
  AdviceCharacter,
  AdviceMessage,
  AdvicePlay,
  ScenarioInfo
} from '../../../shared/protocol'
import { humanizePhase, oneDecimal, signed } from './format'

export type FigureTone = 'amber' | 'moss' | 'blood' | 'plain'

/** One number of a play, with what it counts. */
export interface Figure {
  key: string
  value: string
  label: string
  tone: FigureTone
}

/** A line under the plays: why there is nothing to show, or what the numbers leave out. */
export interface TileNote {
  tone: 'quiet' | 'warn'
  text: string
}

/** The true minus sign, as the other tiles use. */
const MINUS = '−'

/** Statuses where asking again will not help: the user has something to fix, or the host has to be looked at. */
const WARNING_STATUSES: ReadonlySet<string> = new Set(['failed', 'rules-failed', 'rules-missing'])

/** Whether a figure still shows as something once it is rounded to one decimal. */
function isSome(value: number): boolean {
  return Number(value.toFixed(1)) > 0
}

/**
 * What a play comes to: the damage it deals, the kills, the healing, the damage still to take, what it does for next round, and the
 * stamina turns it costs. Healing and next round are left out when they round to nothing; the stamina cost is always there, because
 * "costs nothing" is what makes one play better than another.
 */
export function playFigures(play: AdvicePlay): Figure[] {
  const kills = oneDecimal(play.kills)
  const turns = play.staminaTurns
  return [
    { key: 'damage', value: oneDecimal(play.damage), label: 'damage', tone: 'amber' },
    { key: 'kills', value: kills, label: kills === '1' ? 'kill' : 'kills', tone: 'plain' },
    ...(isSome(play.healing)
      ? [
          {
            key: 'healing',
            value: oneDecimal(play.healing),
            label: 'healed',
            tone: 'moss'
          } as const
        ]
      : []),
    {
      key: 'taken',
      value: oneDecimal(play.damageTaken),
      label: 'taken',
      tone: isSome(play.damageTaken) ? 'blood' : 'plain'
    },
    ...(play.opensDoor
      ? [{ key: 'door', value: 'opens', label: 'the door', tone: 'moss' } as const]
      : []),
    ...(play.progress > 0
      ? [
          {
            key: 'progress',
            value: `${play.progress}`,
            label: play.progress === 1 ? 'hex closer' : 'hexes closer',
            tone: 'moss'
          } as const
        ]
      : []),
    ...(isSome(Math.abs(play.nextRound))
      ? [
          {
            key: 'next',
            value: signed(play.nextRound),
            label: 'next round',
            tone: play.nextRound > 0 ? 'moss' : 'blood'
          } as const
        ]
      : []),
    {
      key: 'stamina',
      value: turns > 0 ? `${MINUS}${turns}` : '0',
      label: turns === 1 ? 'stamina turn' : 'stamina turns',
      tone: turns > 0 ? 'blood' : 'plain'
    }
  ]
}

function hasPhase(phase: string | null): phase is string {
  return phase !== null && phase !== ''
}

/** When the question was asked: `Round 3 · Action selection`. */
export function askedAt(advice: Pick<Advice, 'round' | 'phase'>): string {
  const round = `Round ${advice.round}`
  return hasPhase(advice.phase) ? `${round} · ${humanizePhase(advice.phase)}` : round
}

/** The phase in words, for the middle of a sentence. */
function phaseWords(phase: string): string {
  return humanizePhase(phase).toLowerCase()
}

/**
 * Says so when the game has moved on since the question was asked, because an answer to an earlier moment is not advice for this one.
 * Nothing before the first snapshot, and nothing when either side has no phase to compare.
 */
export function staleness(
  advice: Pick<Advice, 'round' | 'phase'>,
  scenario: ScenarioInfo | null
): string | null {
  if (scenario === null) return null
  if (scenario.round !== advice.round) {
    return `Asked in round ${advice.round}; it is round ${scenario.round} now.`
  }
  if (hasPhase(advice.phase) && hasPhase(scenario.phase) && advice.phase !== scenario.phase) {
    return `Asked during ${phaseWords(advice.phase)}; the game is in ${phaseWords(scenario.phase)} now.`
  }
  return null
}

/** What to say when the host answered but gave no plays: its own words, or the status when a newer host sent none. */
export function answerNote(message: AdviceMessage): TileNote {
  const tone = WARNING_STATUSES.has(message.status) ? 'warn' : 'quiet'
  if (message.message !== null && message.message !== '') return { tone, text: message.message }
  if (message.status === 'answer') return { tone, text: 'The host sent no advice.' }
  return { tone, text: `The host answered “${message.status}”.` }
}

/** What a character's plays do not cover: plays it ran out of time before weighing, and effects the numbers leave out. */
export function coverageNotes(character: AdviceCharacter): TileNote[] {
  return [
    ...(character.complete
      ? []
      : [
          {
            tone: 'warn',
            text: `Out of time: ${character.weighed} of ${character.possible} plays weighed, so a better one may be missing.`
          } as const
        ]),
    ...(character.notPriced.length > 0
      ? [
          {
            tone: 'quiet',
            text: `Effects not counted: ${character.notPriced.join(', ')}.`
          } as const
        ]
      : [])
  ]
}
