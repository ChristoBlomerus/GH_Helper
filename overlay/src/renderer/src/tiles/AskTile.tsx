import { useId } from 'react'
import type { AskView } from '../../../shared/ask'
import type {
  AdviceCharacter,
  AdviceMessage,
  AdvicePlay,
  Plan,
  ScenarioInfo
} from '../../../shared/protocol'
import './ask.css'
import type { CardFaceSize } from './CardFace'
import { PlayCards } from './PlayCards'
import {
  answerNote,
  askedAt,
  coverageNotes,
  playFigures,
  staleness,
  type FigureTone
} from './askText'
import { Note, SharingNote, TileShell } from './parts'
import { ALL_HANDS_PLAN_NOTE, type Sharing } from './sharingText'

interface AskTileProps {
  view: AskView
  /** Where the game is now, to say when the answer is for an earlier moment; null before the first snapshot. */
  scenario: ScenarioInfo | null
  /** The full view gives the steps of every play; the tile gives those of the best only, to fit. */
  full?: boolean
}

const MODE_LABELS: Record<AdviceCharacter['mode'], string> = {
  selection: 'choosing cards',
  turn: 'this turn'
}

const TONE_CLASSES: Record<FigureTone, string> = {
  amber: ' t-amber',
  moss: ' t-moss',
  blood: ' t-blood',
  plain: ''
}

function Play({
  play,
  rank,
  showSteps,
  size
}: {
  play: AdvicePlay
  rank: number
  showSteps: boolean
  size: CardFaceSize
}): React.JSX.Element {
  return (
    <li className={rank === 1 ? 'ask-play ask-play--best' : 'ask-play'} data-testid="ask-play">
      <p className="ask-play__title">
        <span className="ask-play__rank" data-testid="ask-rank">
          {rank}
        </span>
        {play.title}
      </p>
      <p className="ask-figures">
        {playFigures(play).map((figure) => (
          <span key={figure.key} className="ask-fig">
            <span className={`ask-fig__value${TONE_CLASSES[figure.tone]}`}>{figure.value}</span>{' '}
            {figure.label}
          </span>
        ))}
      </p>
      <PlayCards cards={play.cards} lead={play.lead} size={size} />
      <p className="ask-why">{play.why}</p>
      {showSteps && play.steps.length > 0 && (
        <ol className="ask-steps">
          {play.steps.map((step, index) => (
            <li key={`${index}-${step}`}>{step}</li>
          ))}
        </ol>
      )}
    </li>
  )
}

/** How many plays of one character the tile has room for, when it is the only one with plays. */
const PLAYS_FOR_ONE_CHARACTER = 3

/**
 * How many plays of each character to show. The tile has room for the three plays of one character, or the best play of each of several
 * (view mode has no scrolling, so what does not fit would be cut off); the full view has room for all.
 */
function playsShown(characters: readonly AdviceCharacter[], full: boolean): number {
  if (full) return Number.POSITIVE_INFINITY
  const withPlays = characters.filter((c) => c.unavailable === null && c.plays.length > 0).length
  return withPlays > 1 ? 1 : PLAYS_FOR_ONE_CHARACTER
}

function CharacterPlays({
  character,
  headingId,
  full,
  limit
}: {
  character: AdviceCharacter
  headingId: string
  full: boolean
  limit: number
}): React.JSX.Element {
  return (
    <section className="ask-character" aria-labelledby={headingId} data-testid="ask-character">
      <h3 id={headingId} className="ask-character__name">
        {character.name}
        <span className="t-tag">{MODE_LABELS[character.mode]}</span>
      </h3>
      {character.unavailable !== null ? (
        <Note>{character.unavailable}</Note>
      ) : character.plays.length === 0 ? (
        <Note>No plays to suggest.</Note>
      ) : (
        <ol className="ask-plays">
          {character.plays.slice(0, limit).map((play, index) => (
            <Play
              key={`${index}-${play.title}`}
              play={play}
              rank={index + 1}
              showSteps={full || index === 0}
              size={full ? 'full' : 'compact'}
            />
          ))}
        </ol>
      )}
      {coverageNotes(character).map((note) => (
        <Note key={note.text} tone={note.tone}>
          {note.text}
        </Note>
      ))}
    </section>
  )
}

const PLAN_LABELS: Record<Plan['mode'], string> = {
  selection: 'cards together',
  turn: 'with your allies'
}

/**
 * The party's plan where it changes the separate advice: what it gains, then a line for each character in the order they act. Each line has
 * its steps in the full view, and in the tile when there is only one.
 */
function PartyPlan({
  plan,
  headingId,
  full,
  sharing
}: {
  plan: Plan
  headingId: string
  full: boolean
  sharing: Sharing
}): React.JSX.Element {
  const showSteps = full || plan.characters.length === 1
  return (
    <section className="ask-character" aria-labelledby={headingId} data-testid="ask-party">
      <h3 id={headingId} className="ask-character__name">
        Party plan
        <span className="t-tag">{PLAN_LABELS[plan.mode]}</span>
      </h3>
      <p className="ask-party__summary">{plan.summary}</p>
      <ol className="ask-plays">
        {plan.characters.map((seat) => (
          <li
            key={seat.classId}
            className={seat.changed ? 'ask-play ask-play--best' : 'ask-play'}
            data-testid="ask-party-seat"
          >
            <p className="ask-party__who">
              {seat.name}
              {seat.ally && (
                <span
                  className="t-tag"
                  title={
                    seat.fixed
                      ? "Another player's character, which has chosen these cards: the plan keeps them"
                      : "Another player's character: this is a suggestion to pass on"
                  }
                >
                  {seat.fixed ? 'ally, chosen' : 'ally'}
                </span>
              )}
              {seat.changed && <span className="t-tag">changed</span>}
            </p>
            <p className="ask-party__cards">{seat.title}</p>
            <PlayCards cards={seat.cards} lead={seat.lead} size={full ? 'full' : 'compact'} />
            {showSteps && seat.steps.length > 0 && (
              <ol className="ask-steps">
                {seat.steps.map((step, index) => (
                  <li key={`${index}-${step}`}>{step}</li>
                ))}
              </ol>
            )}
          </li>
        ))}
      </ol>
      {plan.characters.some((seat) => seat.ally) && (
        <SharingNote sharing={sharing} text={ALL_HANDS_PLAN_NOTE} />
      )}
    </section>
  )
}

function Answer({
  message,
  plan,
  scenario,
  full
}: {
  message: AdviceMessage
  plan: Plan | null | undefined
  scenario: ScenarioInfo | null
  full: boolean
}): React.JSX.Element {
  const idPrefix = useId()
  const advice = message.advice
  if (message.status !== 'answer' || advice === null) {
    const note = answerNote(message)
    return <Note tone={note.tone}>{note.text}</Note>
  }

  const stale = staleness(advice, scenario)
  const nothing = advice.characters.length === 0 && advice.note === null
  const limit = playsShown(advice.characters, full)
  // A plan that changes something takes the place of the separate advice; one that does not only says so.
  const changes = plan?.characters.some((seat) => seat.changed) ?? false
  const separate = full || !changes
  return (
    <>
      <p className="ask-when">{askedAt(advice)}</p>
      {stale !== null && <Note tone="warn">{stale} Press F10 to ask again.</Note>}
      {advice.provisional && (
        <Note>
          Who is acting is not known yet, so every character with two cards chosen is shown.
        </Note>
      )}
      {advice.note !== null && <Note>{advice.note}</Note>}
      {nothing && <Note>Nothing to advise right now.</Note>}
      {advice.planFollows && plan === undefined && <Note>Working out the party plan…</Note>}
      {plan && changes && (
        <PartyPlan
          plan={plan}
          headingId={`${idPrefix}-party`}
          full={full}
          sharing={scenario?.sharing}
        />
      )}
      {plan && !changes && <Note>{plan.summary}</Note>}
      {separate &&
        advice.characters.map((character) => (
          <CharacterPlays
            key={character.classId}
            character={character}
            headingId={`${idPrefix}-${character.classId}`}
            full={full}
            limit={limit}
          />
        ))}
      {!full && (advice.characters.length > 1 || changes) && (
        <p className="t-foot t-muted">Every play and every step: Shift+F9, then What next?</p>
      )}
    </>
  )
}

function Body({ view, scenario, full }: Required<AskTileProps>): React.JSX.Element {
  switch (view.phase) {
    case 'idle':
      return <Note>Press F10 for the best plays right now.</Note>
    case 'asking':
      return <Note>Working out your best plays…</Note>
    case 'failed':
      return <Note tone="warn">{view.reason}</Note>
    case 'answered':
      return <Answer message={view.message} plan={view.plan} scenario={scenario} full={full} />
  }
}

/**
 * "What should I do next?": the top plays the host found for the character acting, each with what it comes to and one sentence on why.
 * The question is asked with a hotkey (F10), so the tile shows where it has got to: waiting for the key, working, the answer, or why
 * there is none. An answer stays until the next question, and says so when the game has moved on since it was asked.
 */
export function AskTile({ view, scenario, full = false }: AskTileProps): React.JSX.Element {
  return (
    <TileShell id="ask" title="What next?">
      <Body view={view} scenario={scenario} full={full} />
    </TileShell>
  )
}
