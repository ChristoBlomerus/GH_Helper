import type { TileSet } from '../../../shared/protocol'
import { UNAVAILABLE_NOTES } from './availability'
import { Note, TileShell } from './parts'
import { momentSize, timelineGeometry, type Timeline } from './momentsText'
import { newRecordLine, newRecords } from './recordsText'
import './moments.css'

type Moment = TileSet['moments']['all'][number]

interface MomentsTileProps {
  tile: TileSet['moments']
  /** The full view adds the timeline and lists every moment; the tile gives the latest and the biggest three, to fit. */
  full?: boolean
  /** The campaign's records (§4l): a line for each figure that has beaten its character's best, above the moments. */
  records?: TileSet['records']
}

const TITLE = 'Key moments'

/** The tile has room for this many record lines; the full view lists them all. */
const RECORD_LINES_ON_TILE = 2

/** A line for each new record of the scenario, set apart like the newest moment. */
function RecordLines({
  records,
  full
}: {
  records: TileSet['records'] | undefined
  full: boolean
}): React.JSX.Element | null {
  const fresh = newRecords(records)
  if (fresh.length === 0) return null
  const shown = full ? fresh : fresh.slice(0, RECORD_LINES_ON_TILE)
  return (
    <ul className="moments" data-testid="moments-records">
      {shown.map((record) => (
        <li key={`${record.classId}-${record.stat}`} className="moment moment--new">
          <span className="moment__round" aria-hidden="true">
            ★
          </span>
          <span className="moment__text">New record: {newRecordLine(record)}</span>
        </li>
      ))}
      {shown.length < fresh.length && (
        <li className="moment">
          <span className="moment__round" />
          <span className="moment__text t-muted">
            and {fresh.length - shown.length} more on the Records page
          </span>
        </li>
      )}
    </ul>
  )
}

/** One moment: its round, the sentence, and its size when it has one (an exhaustion is a size of nothing). */
function MomentLine({ moment, isNew }: { moment: Moment; isNew?: boolean }): React.JSX.Element {
  const size = momentSize(moment)
  return (
    <li
      className={isNew === true ? 'moment moment--new' : 'moment'}
      data-kind={moment.kind}
      data-testid="moment-row"
    >
      <span className="moment__round">R{moment.round}</span>
      <span className="moment__text">{moment.text}</span>
      {size !== null && <span className="moment__size">{size}</span>}
    </li>
  )
}

function sameMoment(a: Moment | null, b: Moment): boolean {
  return a !== null && a.round === b.round && a.text === b.text
}

/** The win chance at the start of each round with the moments marked under it, in the scenario's own rounds. */
function MomentsTimeline({ timeline }: { timeline: Timeline }): React.JSX.Element {
  return (
    <svg
      className="moments-timeline"
      viewBox={`0 0 ${timeline.width} ${timeline.height}`}
      role="img"
      aria-label="Win chance at the start of each round, with the key moments marked"
      data-testid="moments-timeline"
    >
      {timeline.grid.map((line) => (
        <g key={line.label}>
          <line
            className="moments-timeline__grid"
            x1={timeline.left}
            x2={timeline.right}
            y1={line.y}
            y2={line.y}
          />
          <text
            className="moments-timeline__label"
            x={timeline.left - 4}
            y={line.y + 3}
            textAnchor="end"
          >
            {line.label}
          </text>
        </g>
      ))}
      {timeline.ticks.map((tick) => (
        <text
          key={tick.round}
          className="moments-timeline__label"
          x={tick.x}
          y={timeline.height - 2}
          textAnchor="middle"
        >
          {tick.round}
        </text>
      ))}
      {timeline.paths.map((path) => (
        <path key={path} className="moments-timeline__line" d={path} />
      ))}
      {timeline.marks.map((mark) => (
        <circle
          key={mark.key}
          className="moments-timeline__mark"
          data-kind={mark.kind}
          data-testid="moment-mark"
          cx={mark.x}
          cy={mark.y}
          r={3.5}
        >
          <title>{mark.text}</title>
        </circle>
      ))}
    </svg>
  )
}

/**
 * The moments that made a difference the stats do not show (docs/phase-4-review-plan.md §4k): the latest and the three biggest, each a sentence
 * with how much it changed the win chance. The full view puts them on a timeline of the win chance, and lists them all.
 */
export function MomentsTile({ tile, full = false, records }: MomentsTileProps): React.JSX.Element {
  const note = UNAVAILABLE_NOTES.get(tile.availability)
  const empty = tile.all.length === 0

  if (empty) {
    return (
      <TileShell id="moments" title={TITLE}>
        <RecordLines records={records} full={full} />
        <Note>{note?.text ?? 'No key moments yet'}</Note>
      </TileShell>
    )
  }

  const timeline = full && tile.series.length > 0 ? timelineGeometry(tile.series, tile.all) : null
  return (
    <TileShell id="moments" title={TITLE}>
      <RecordLines records={records} full={full} />
      {timeline !== null && <MomentsTimeline timeline={timeline} />}
      {!full &&
        tile.newest !== null &&
        !tile.top.some((moment) => sameMoment(tile.newest, moment)) && (
          <ul className="moments">
            <MomentLine moment={tile.newest} isNew />
          </ul>
        )}
      <ul className="moments" data-testid="moments-top">
        {(full ? tile.all : tile.top).map((moment) => (
          <MomentLine
            key={`${moment.round}-${moment.kind}-${moment.text}`}
            moment={moment}
            isNew={sameMoment(tile.newest, moment)}
          />
        ))}
      </ul>
      <p className="t-foot t-muted">
        {note !== undefined && <>{note.text} Sizes are in health. </>}A size in points is what the
        moment changed in the win chance; a size in health is for a moment the win chance has no
        model for.
      </p>
    </TileShell>
  )
}
