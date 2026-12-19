import type { TileSet } from '../../../shared/protocol'
import { figureOf, recordNote } from './recordsText'
import './records.css'

interface RecordMarkProps {
  records?: TileSet['records']
  classId: string
  stat: string
}

/** A star beside a figure that has beaten its character's best of this campaign (docs/phase-4-review-plan.md §4l); nothing otherwise. */
export function RecordMark({ records, classId, stat }: RecordMarkProps): React.JSX.Element | null {
  const figure = figureOf(records, classId, stat)
  if (figure === null || !figure.isNew) return null
  return (
    <span className="t-record" title={recordNote(figure)} data-testid={`record-${classId}-${stat}`}>
      <span aria-hidden="true">★</span>
      <span className="t-sr">{recordNote(figure)}</span>
    </span>
  )
}
