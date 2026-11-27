import { useId } from 'react'
import type { AskView } from '../../../shared/ask'
import type {
  AdviceCharacter,
  AdviceMessage,
  AdvicePlay,
  ScenarioInfo
} from '../../../shared/protocol'
import './ask.css'
import {
  answerNote,
  askedAt,
  coverageNotes,
  playFigures,
  staleness,
  type FigureTone
} from './askText'
import { Note, TileShell } from './parts'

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
  showSteps
}: {
  play: AdvicePlay
  rank: number
  showSteps: boolean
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

function Answer({
  message,
  scenario,
  full
}: {
  message: AdviceMessage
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
      {advice.characters.map((character) => (
        <CharacterPlays
          key={character.classId}
          character={character}
          headingId={`${idPrefix}-${character.classId}`}
          full={full}
          limit={limit}
        />
      ))}
      {!full && advice.characters.length > 1 && (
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
      return <Answer message={view.message} scenario={scenario} full={full} />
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
