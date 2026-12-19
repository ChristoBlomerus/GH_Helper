import type { TileSet } from '../../../shared/protocol'
import { Note, TileShell } from './parts'
import { newRecordLine, newRecords, playedText, statLabel, type RecordFigure } from './recordsText'
import './records.css'

interface RecordsTileProps {
  tile: TileSet['records']
  /** The full view tables every stat of every character against its bests; the tile lists only the new records. */
  full?: boolean
}

const TITLE = 'Records'

const UNAVAILABLE: ReadonlyMap<string, string> = new Map([
  ['off', 'Records are off: the host was started without a records folder.']
])

const NO_CAMPAIGN_NOTE =
  'This journal does not say which campaign it is (plugin 0.4.0 or later does), so its scenarios are kept together as “No campaign”, and a scenario is not told from another.'

/** A best and the scenario it was set in; a dash when the character has none. */
function BestCell({
  best,
  scenario
}: {
  best: number | null
  scenario: string | null
}): React.JSX.Element {
  if (best === null) return <td className="t-num t-muted">–</td>
  return (
    <td className="t-num">
      {best}
      {scenario !== null && <span className="t-sub">{scenario}</span>}
    </td>
  )
}

function FigureRow({ figure }: { figure: RecordFigure }): React.JSX.Element {
  const beatsHere = figure.bestHere !== null && figure.now > figure.bestHere && figure.bestHere > 0
  return (
    <tr data-testid={`records-row-${figure.stat}`}>
      <th scope="row" className="t-name">
        {statLabel(figure.stat)}
      </th>
      <td className={figure.isNew ? 't-num t-big records-table__beaten' : 't-num t-big'}>
        {figure.now}
        {figure.isNew && <span aria-label="new record"> ★</span>}
      </td>
      <BestCell best={figure.best} scenario={figure.bestScenario} />
      <td className={beatsHere ? 't-num records-table__beaten' : 't-num'}>
        {figure.bestHere === null ? <span className="t-muted">–</span> : figure.bestHere}
      </td>
    </tr>
  )
}

/**
 * How each character is doing against its own bests in this campaign (docs/phase-4-review-plan.md §4l). The tile lists the new records of this
 * scenario; the full view tables every stat of every character against the best of any finished scenario and the best of this one.
 */
export function RecordsTile({ tile, full = false }: RecordsTileProps): React.JSX.Element {
  const unavailable = UNAVAILABLE.get(tile.availability)
  if (unavailable !== undefined) {
    return (
      <TileShell id="records" title={TITLE}>
        <Note>{unavailable}</Note>
      </TileShell>
    )
  }
  if (tile.characters.length === 0) {
    return (
      <TileShell id="records" title={TITLE}>
        <Note>No party yet</Note>
      </TileShell>
    )
  }

  const fresh = newRecords(tile)
  return (
    <TileShell id="records" title={TITLE}>
      {fresh.length > 0 ? (
        <ul className="records" data-testid="records-new">
          {fresh.map((record) => (
            <li
              key={`${record.classId}-${record.stat}`}
              className="record"
              data-testid="record-row"
            >
              <span className="record__star" aria-hidden="true">
                ★
              </span>
              {newRecordLine(record)}
            </li>
          ))}
        </ul>
      ) : (
        <Note>No new records in this scenario yet</Note>
      )}
      {full &&
        tile.characters.map((character) => (
          <section key={character.classId} data-testid={`records-${character.classId}`}>
            <h3 className="records-character">{character.name}</h3>
            <table className="t-table records-table">
              <thead>
                <tr>
                  <th scope="col">
                    <span className="t-sr">Stat</span>
                  </th>
                  <th scope="col" title="This scenario so far">
                    Now
                  </th>
                  <th
                    scope="col"
                    title="The best of any finished scenario of the campaign, and where it was set"
                  >
                    Best
                  </th>
                  <th scope="col" title="The best of an earlier finish of this same scenario">
                    Best here
                  </th>
                </tr>
              </thead>
              <tbody>
                {character.figures.map((figure) => (
                  <FigureRow key={figure.stat} figure={figure} />
                ))}
              </tbody>
            </table>
          </section>
        ))}
      <p className="t-foot t-muted">
        {playedText(tile.played)} A scenario the players resigned from counts for nothing, and one
        played over two launches is added together. A new record needs an earlier best above zero to
        beat.
      </p>
      {!tile.campaignKnown && <p className="t-foot t-muted">{NO_CAMPAIGN_NOTE}</p>}
    </TileShell>
  )
}
