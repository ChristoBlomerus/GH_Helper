import type { TileSet } from '../../../shared/protocol'
import { signed } from './format'
import { Note, TileShell } from './parts'
import {
  helpedParts,
  judgedText,
  pendingText,
  selfishText,
  teamworkText,
  type TeamRow
} from './teamText'
import './team.css'

interface TeamTileProps {
  tile: TileSet['team']
  /** The full view lists every judged turn and every line the journal gave; the tile shows the latest few of the lines. */
  full?: boolean
}

const TITLE = 'Team synergy'

/** The tile has room for this many lines of what the journal shows; the full view lists them all. */
const EVIDENCE_ON_TILE = 3

function Helped({ row }: { row: TeamRow }): React.JSX.Element {
  const parts = helpedParts(row.helped)
  if (parts.length === 0) return <span className="t-muted">–</span>
  return (
    <ul className="team-helped">
      {parts.map((part) => (
        <li key={part.key} className="team-helped__part" data-testid={`team-helped-${part.key}`}>
          <span className="team-helped__value">{part.value}</span> {part.label}
        </li>
      ))}
    </ul>
  )
}

function CharacterRow({ row }: { row: TeamRow }): React.JSX.Element {
  return (
    <>
      <tr data-testid={`team-row-${row.id}`}>
        <th scope="row" className="t-name">
          {row.name}
        </th>
        <td className="t-num t-big">{teamworkText(row.teamwork)}</td>
        <td className="t-num">{selfishText(row)}</td>
        <td className="team-helped-cell">
          <Helped row={row} />
        </td>
        <td className="t-num">
          {row.heldBack === 0 ? <span className="t-muted">0</span> : row.heldBack}
        </td>
      </tr>
      {row.worstSelfish !== null && (
        <tr className="team-worst" data-testid={`team-worst-${row.id}`}>
          <td colSpan={5}>{row.worstSelfish}</td>
        </tr>
      )}
    </>
  )
}

/**
 * How the party played together (docs/phase-4-play-plan.md §4p): the party's and each character's teamwork once the advisor has judged their turns,
 * what each character did for the others, and the lines where the journal shows one may have left another unable to act. It says what was found,
 * never who is at fault.
 */
export function TeamTile({ tile, full = false }: TeamTileProps): React.JSX.Element {
  if (tile.rows.length === 0) {
    return (
      <TileShell id="team" title={TITLE}>
        <Note>No party yet</Note>
      </TileShell>
    )
  }

  const shown = full ? tile.evidence : tile.evidence.slice(-EVIDENCE_ON_TILE)
  const pending = pendingText(tile.pending)
  return (
    <TileShell id="team" title={TITLE}>
      <p className="team-party" data-testid="team-party">
        <span className="team-party__label">Party teamwork</span>{' '}
        <span className="t-big">{teamworkText(tile.party)}</span>{' '}
        <span className="t-muted">{judgedText(tile.judged)}</span>
      </p>
      <table className="t-table team-table">
        <thead>
          <tr>
            <th scope="col">
              <span className="t-sr">Character</span>
            </th>
            <th
              scope="col"
              title="Teamwork: how much of the team value of its judged turns the character delivered, its own score"
            >
              Teamwork
            </th>
            <th
              scope="col"
              title="Selfish: turns that gained its own figures at the team's cost, of the turns judged"
            >
              Selfish
            </th>
            <th
              scope="col"
              className="team-helped-head"
              title="Helped: what it did for the others, each in its own unit"
            >
              Helped
            </th>
            <th
              scope="col"
              title="Held back: times the journal shows it may have left an ally unable to act"
            >
              Held back
            </th>
          </tr>
        </thead>
        <tbody>
          {tile.rows.map((row) => (
            <CharacterRow key={row.id} row={row} />
          ))}
        </tbody>
      </table>
      {shown.length > 0 && (
        <ul className="team-evidence" data-testid="team-evidence">
          {shown.map((line, index) => (
            <li
              key={`${line.round}-${line.kind}-${line.actor}-${line.other}-${index}`}
              className="team-line"
            >
              <span className="team-line__round">R{line.round}</span>
              <span className="team-line__text">{line.text}</span>
            </li>
          ))}
          {!full && tile.evidence.length > shown.length && (
            <li className="team-line">
              <span className="team-line__round" />
              <span className="team-line__text t-muted">
                and {tile.evidence.length - shown.length} earlier on the Team page
              </span>
            </li>
          )}
        </ul>
      )}
      {full && tile.turns.length > 0 && (
        <table className="t-table team-turns" data-testid="team-turns">
          <thead>
            <tr>
              <th scope="col">Round</th>
              <th scope="col">Character</th>
              <th scope="col">Played</th>
              <th scope="col">Best for the team</th>
              <th
                scope="col"
                title="What the turn gave the team above the worst turn weighed, in health"
              >
                Gain
              </th>
              <th scope="col" title="What the turn gave up against the best one, in health">
                Cost
              </th>
              <th
                scope="col"
                title="What the turn gave the character's own figures against the team's best turn, in health"
              >
                For itself
              </th>
            </tr>
          </thead>
          <tbody>
            {tile.turns.map((turn, index) => (
              <tr
                key={`${turn.round}-${turn.id}-${index}`}
                className={turn.selfish ? 'team-turn team-turn--selfish' : 'team-turn'}
              >
                <td className="t-num">{turn.round}</td>
                <th scope="row" className="t-name">
                  {turn.name}
                  {turn.selfish && <span className="t-tag">selfish</span>}
                </th>
                <td>
                  {turn.played}
                  {!turn.aimMatched && (
                    <span
                      className="t-tag"
                      title="The aim was not found in the journal, so the best turn with the same cards was judged in its place"
                    >
                      aim not matched
                    </span>
                  )}
                </td>
                <td>{turn.bestForTeam}</td>
                <td className="t-num">{signed(turn.gain)}</td>
                <td className="t-num">{signed(-turn.cost)}</td>
                <td className="t-num">{signed(turn.ownGain)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {pending !== null && (
        <p className="t-foot t-muted" data-testid="team-pending">
          {pending}
        </p>
      )}
      <p className="t-foot t-muted">
        Teamwork: how much of the team value of its judged turns a character delivered (its own
        score). Selfish: turns that gained its own figures at the team’s cost. Helped: what it did
        for the others, each in its own unit. Held back: times the journal shows it may have left an
        ally unable to act, a kill before their attack or an element used up. This says what was
        found, not who is at fault.
      </p>
    </TileShell>
  )
}
