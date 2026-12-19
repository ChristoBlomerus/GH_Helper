import { Fragment } from 'react'
import type {
  CatalogueCard,
  CatalogueHalf,
  CatalogueSegment,
  PlayCard
} from '../../../shared/protocol'
import './cardFace.css'
import { iconFor } from './cardIcons'

export type CardFaceSize = 'compact' | 'full'

type Slot = PlayCard['slot']

interface CardFaceProps {
  card: CatalogueCard
  /** How the play uses the card; absent when the card is only being shown, and both halves are then in full. */
  play?: Pick<PlayCard, 'slot' | 'order' | 'isDefault' | 'loses' | 'item'>
  /** The card leads the play: its initiative is the one the character acts at, and is circled. */
  lead?: boolean
  /** `compact` folds the half that is not played to one dimmed line; `full` shows both halves in full. */
  size: CardFaceSize
}

const SLOT_LABELS: Record<Slot, string> = { top: 'Top', bottom: 'Bottom' }

const segment = (t: CatalogueSegment['t'], v: string): CatalogueSegment => ({ t, v })

/** What a half does when the card's own half is not played: the default attack or move of its slot. */
const DEFAULT_ROWS: Record<Slot, CatalogueSegment[][]> = {
  top: [[segment('text', 'Default'), segment('icon', 'Attack'), segment('amount', '2')]],
  bottom: [[segment('text', 'Default'), segment('icon', 'Move'), segment('amount', '2')]]
}

function SegmentView({ part }: { part: CatalogueSegment }): React.JSX.Element {
  if (part.t === 'icon') {
    const icon = iconFor(part.v)
    return (
      <span
        className={`cf-icon cf-icon--${icon.tone}`}
        title={icon.label}
        role="img"
        aria-label={icon.label}
      >
        {icon.glyph}
      </span>
    )
  }
  if (part.t === 'amount') return <b className="cf-amount">{part.v}</b>
  return <span>{part.v}</span>
}

function RowView({ row }: { row: readonly CatalogueSegment[] }): React.JSX.Element {
  return (
    <p className="cf-row">
      {row.map((part, index) => (
        <Fragment key={`${index}-${part.t}-${part.v}`}>
          {index > 0 && ' '}
          <SegmentView part={part} />
        </Fragment>
      ))}
    </p>
  )
}

/** A row as plain words, for the one dimmed line a folded half is. */
function rowText(row: readonly CatalogueSegment[]): string {
  return row.map((part) => (part.t === 'icon' ? iconFor(part.v).glyph : part.v)).join(' ')
}

/** The marks under a half: what happens to the card, what stays, and what it earns. */
function marksOf(
  half: CatalogueHalf,
  played: boolean,
  play: CardFaceProps['play']
): { key: string; className: string; text: string }[] {
  const lost = play === undefined ? half.pile !== 'discard' : played && play.loses
  const marks: { key: string; className: string; text: string }[] = []
  if (played && play?.isDefault)
    marks.push({ key: 'default', className: 'cf-tag--default', text: 'default' })
  if (played && play?.item)
    marks.push({ key: 'item', className: 'cf-tag--item', text: `via ${play.item}` })
  if (lost) {
    const forGood = half.pile === 'permanently-lost'
    marks.push({ key: 'lost', className: 'cf-tag--lost', text: forGood ? 'lost for good' : 'lost' })
  }
  if (half.persistent) marks.push({ key: 'stays', className: 'cf-tag--stays', text: 'stays' })
  if (half.round) marks.push({ key: 'round', className: 'cf-tag--round', text: 'this round' })
  if (half.xp > 0) marks.push({ key: 'xp', className: 'cf-tag--xp', text: `★${half.xp}` })
  return marks
}

function HalfView({
  slot,
  half,
  play,
  size
}: {
  slot: Slot
  half: CatalogueHalf
  play: CardFaceProps['play']
  size: CardFaceSize
}): React.JSX.Element {
  const played = play !== undefined && play.slot === slot
  const dimmed = play !== undefined && !played
  if (dimmed && size === 'compact') {
    const first = half.rows.at(0)
    return (
      <p
        className="card-half card-half--fold"
        data-testid="card-half"
        data-half={slot}
        data-played="false"
      >
        {SLOT_LABELS[slot]}: {first === undefined ? 'nothing' : rowText(first)}
      </p>
    )
  }

  const rows = played && play.isDefault ? DEFAULT_ROWS[slot] : half.rows
  const marks = marksOf(half, played, play)
  const className = [
    'card-half',
    play !== undefined && 'card-half--numbered',
    played && 'card-half--played',
    dimmed && 'card-half--dim'
  ]
    .filter(Boolean)
    .join(' ')
  return (
    <section
      className={className}
      data-testid="card-half"
      data-half={slot}
      data-played={played ? 'true' : 'false'}
    >
      {played && (
        <span
          className="card-half__order"
          data-testid="card-order"
          aria-label={play.order === 1 ? 'Played first' : 'Played second'}
        >
          {play.order}
        </span>
      )}
      {rows.map((row, index) => (
        <RowView key={`${index}-${rowText(row)}`} row={row} />
      ))}
      {(marks.length > 0 || half.tracker > 0) && (
        <p className="cf-marks">
          {marks.map((mark) => (
            <span key={mark.key} className={`cf-tag ${mark.className}`}>
              {mark.text}
            </span>
          ))}
          {half.tracker > 0 && (
            <span
              className="cf-tracker"
              role="img"
              aria-label={`XP tracker, ${half.tracker} boxes`}
            >
              {Array.from({ length: half.tracker }, (_, index) => (
                <span key={index} className="cf-box" />
              ))}
            </span>
          )}
        </p>
      )}
    </section>
  )
}

/**
 * An ability card drawn from the host's catalogue (docs/phase-4-plan.md §4e): its name, its initiative and both halves as rows of words,
 * icons and numbers. Given a play, the half to play is outlined with its order, and the other half is dimmed (folded to one line when
 * compact); a default action, a lost card and an item are marked.
 */
export function CardFace({ card, play, lead = false, size }: CardFaceProps): React.JSX.Element {
  return (
    <article
      className={`card-face card-face--${size}`}
      data-testid="card-face"
      data-card-id={card.id}
      aria-label={`${card.name}, initiative ${card.initiative}`}
    >
      <header className="card-face__head">
        <span
          className={lead ? 'card-face__init card-face__init--lead' : 'card-face__init'}
          data-testid="card-initiative"
          title={lead ? 'Initiative the character acts at' : 'Initiative'}
        >
          {card.initiative}
        </span>
        <span className="card-face__name">{card.name}</span>
        <span className="card-face__level" title="Card level">
          {card.level}
        </span>
      </header>
      <HalfView slot="top" half={card.top} play={play} size={size} />
      <HalfView slot="bottom" half={card.bottom} play={play} size={size} />
    </article>
  )
}
