import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES } from './availability'
import { oneDecimal } from './format'
import { Note, TileShell } from './parts'
import { PlayCards } from './PlayCards'
import {
  KIND_LABELS,
  byRound,
  figuresText,
  latestRound,
  lineText,
  pendingText,
  rankText,
  turnsText,
  verdictChip,
  type ReviewRow
} from './reviewText'
import './review.css'

interface ReviewTileProps {
  tile: TileSet['review']
  /** The full view lists every round of the scenario; the tile gives the latest round only, to fit. */
  full?: boolean
}

type ReviewPlay = ReviewRow['advised']

const TONE_CLASSES = { moss: ' t-moss', amber: ' t-amber', plain: '' } as const

function Side({ label, play }: { label: string; play: ReviewPlay | null }): React.JSX.Element {
  if (play === null) {
    return (
      <div className="review-side">
        <p className="review-side__label">{label}</p>
        <p className="review-side__none" data-testid="review-unweighed">
          Not one the advisor ranked: it ran out of time, or the play is not one it can read.
        </p>
      </div>
    )
  }
  return (
    <div className="review-side">
      <p className="review-side__label">{label}</p>
      <p className="review-side__title">{play.title}</p>
      <PlayCards cards={play.cards} lead={play.lead} size="compact" />
      <p className="review-side__score">score {oneDecimal(play.score)}</p>
    </div>
  )
}

function Moment({ row }: { row: ReviewRow }): React.JSX.Element {
  const chip = verdictChip(row)
  const rank = rankText(row)
  // Played as advised: one side says it all.
  const asAdvised = row.played !== null && row.rank === 1
  return (
    <li className="review-moment" data-testid="review-moment">
      <p className="review-moment__head">
        <span className="review-moment__who">{row.name}</span>
        <span className="review-moment__kind">{KIND_LABELS[row.kind]}</span>
        {rank !== null && (
          <span className="review-moment__rank" data-testid="review-rank">
            played {rank}
          </span>
        )}
        <span
          className={`review-chip${TONE_CLASSES[chip.tone]}`}
          data-testid="review-verdict"
          data-verdict={row.verdict}
        >
          {chip.text}
        </span>
      </p>
      <div className="review-sides">
        {asAdvised ? (
          <Side label="Advice, as played" play={row.advised} />
        ) : (
          <>
            <Side label="Advice" play={row.advised} />
            <Side label="You played" play={row.played} />
          </>
        )}
      </div>
      {row.actual !== null && (
        <p className="review-moment__figures" data-testid="review-figures">
          Did: {figuresText(row.actual, row.predicted)}
        </p>
      )}
    </li>
  )
}

function Moments({ rows }: { rows: readonly ReviewRow[] }): React.JSX.Element {
  return (
    <ol className="review-moments">
      {rows.map((row) => (
        <Moment key={`${row.round}-${row.classId}-${row.kind}`} row={row} />
      ))}
    </ol>
  )
}

/**
 * What the advisor would have said at each of your choices and turns, set against what you did (docs/phase-4-plan.md §4f). Both sides
 * are the advisor's own scores on the same board, so the gap is how much better its play looked to it, not a grade.
 */
export function ReviewTile({ tile, full = false }: ReviewTileProps): React.JSX.Element {
  const unavailable = UNAVAILABLE_NOTES.get(tile.availability)
  if (unavailable !== undefined) {
    return (
      <TileShell id="review" title="Review">
        <Note tone={unavailable.tone}>{unavailable.text}</Note>
      </TileShell>
    )
  }
  const pending = pendingText(tile.pending)
  if (tile.rows.length === 0) {
    return (
      <TileShell id="review" title="Review">
        <Note>
          {pending ?? 'Nothing to review yet: each choice and turn is judged once it is over.'}
        </Note>
      </TileShell>
    )
  }

  return (
    <TileShell id="review" title="Review">
      {full ? (
        byRound(tile.rows).map((group) => (
          <section key={group.round} className="review-round" aria-label={`Round ${group.round}`}>
            <h3 className="review-round__title">Round {group.round}</h3>
            <Moments rows={group.rows} />
          </section>
        ))
      ) : (
        <>
          <p className="review-round__title" data-testid="review-round">
            Round {tile.rows[0].round}
          </p>
          <Moments rows={latestRound(tile.rows)} />
        </>
      )}
      {tile.line !== null && (
        <p className="t-foot" data-testid="review-line">
          {lineText(tile.line)}
        </p>
      )}
      {tile.line !== null && turnsText(tile.line) !== null && (
        <p className="t-foot" data-testid="review-turns">
          {turnsText(tile.line)}
        </p>
      )}
      {pending !== null && <p className="t-foot t-muted">{pending}</p>}
    </TileShell>
  )
}
