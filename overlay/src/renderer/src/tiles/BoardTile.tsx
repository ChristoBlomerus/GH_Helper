import type { AppStatus } from '../../../shared/appStatus'
import type { StateMessage, TileSet } from '../../../shared/protocol'
import { describeBoardStatus } from './boardStatus'
import { factionLabel, humanizePhase } from './format'
import { Note, TileShell } from './parts'

interface BoardTileProps {
  state: StateMessage | null
  status: AppStatus | null
  /** True when the live journal has stopped moving; see `useJournalQuiet`. */
  quiet: boolean
}

function Round({ scenario }: { scenario: StateMessage['scenario'] }): React.JSX.Element {
  return (
    <div className="t-scenario">
      <p className="t-round" data-testid="scenario-round">
        <span className="t-round__label">Round</span>{' '}
        <span className="t-round__num">{scenario.round}</span>
      </p>
      <div className="t-scenario__side">
        <p className="t-phase" data-testid="scenario-phase">
          {humanizePhase(scenario.phase)}
        </p>
        {scenario.finished && <span className="t-badge">Scenario finished</span>}
        {scenario.resumedAtRound !== null && (
          <p className="t-sub">Joined at round {scenario.resumedAtRound}</p>
        )}
      </div>
    </div>
  )
}

function Monsters({ monsters }: { monsters: TileSet['board']['monsters'] }): React.JSX.Element {
  if (monsters.length === 0) return <Note>No monsters on the board</Note>
  return (
    <table className="t-table t-monsters">
      <thead>
        <tr>
          <th scope="col">
            <span className="t-sr">Side</span>
          </th>
          <th scope="col">Count</th>
          <th scope="col">Health</th>
        </tr>
      </thead>
      <tbody>
        {monsters.map((monster) => (
          <tr key={monster.faction}>
            <th scope="row" className="t-name">
              {factionLabel(monster.faction)}
            </th>
            <td className="t-num t-big">{monster.count}</td>
            <td className="t-num">{monster.health}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

function ElementGroup({
  label,
  elements
}: {
  label: string
  elements: readonly string[]
}): React.JSX.Element | null {
  if (elements.length === 0) return null
  return (
    <div className="t-elements__group" role="group" aria-label={`${label} elements`}>
      <span className="t-muted">{label}</span>
      {elements.map((element) => (
        <span key={element} className={`t-elem t-elem--${element.toLowerCase()}`}>
          {element}
        </span>
      ))}
    </div>
  )
}

function Elements({ board }: { board: TileSet['board'] }): React.JSX.Element {
  if (board.strongElements.length === 0 && board.waningElements.length === 0) {
    return <Note>No elements infused</Note>
  }
  return (
    <div className="t-elements">
      <ElementGroup label="Strong" elements={board.strongElements} />
      <ElementGroup label="Waning" elements={board.waningElements} />
    </div>
  )
}

/** The scenario at a glance (round, phase, who is on the board, which elements are up) and the one line saying what the overlay follows. */
export function BoardTile({ state, status, quiet }: BoardTileProps): React.JSX.Element {
  const line = describeBoardStatus(status, quiet)
  const board = state?.tiles.board
  return (
    <TileShell id="board" title="Board">
      {state === null || board === undefined ? (
        <Note>Waiting for the first snapshot from the game.</Note>
      ) : (
        <>
          <Round scenario={state.scenario} />
          {board.hasLive ? (
            <>
              <Monsters monsters={board.monsters} />
              <Elements board={board} />
            </>
          ) : (
            <Note>No scenario running in the game</Note>
          )}
        </>
      )}
      <p
        className={line.tone === 'warn' ? 't-status t-status--warn' : 't-status'}
        data-testid="host-state"
        data-run-state={line.runState}
      >
        {line.text}
      </p>
    </TileShell>
  )
}
