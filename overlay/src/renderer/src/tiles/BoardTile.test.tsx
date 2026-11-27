import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { AppStatus } from '../../../shared/appStatus'
import type { StateMessage } from '../../../shared/protocol'
import { fixtureState } from '../../../shared/protocolFixtures'
import { BoardTile } from './BoardTile'

function stateWith(patch: {
  scenario?: Partial<StateMessage['scenario']>
  board?: Partial<StateMessage['tiles']['board']>
}): StateMessage {
  const base = fixtureState()
  return {
    ...base,
    scenario: { ...base.scenario, ...patch.scenario },
    tiles: { ...base.tiles, board: { ...base.tiles.board, ...patch.board } }
  }
}

function statusWith(
  runState: AppStatus['run']['state'],
  patch: Partial<AppStatus> = {}
): AppStatus {
  const run: AppStatus['run'] =
    runState === 'restarting'
      ? { state: 'restarting', inMs: 500, attempt: 1, lastExit: 'exit code 1' }
      : ({ state: runState } as AppStatus['run'])
  return { run, hostMode: 'live', status: null, ...patch }
}

describe('BoardTile', () => {
  it('shows the round as a numeral and the phase in words', () => {
    render(
      <BoardTile
        state={stateWith({ scenario: { round: 6, phase: 'Action' } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByTestId('scenario-round')).toHaveTextContent('Round 6')
    expect(screen.getByTestId('scenario-phase')).toHaveTextContent(/^Action$/)
  })

  it('puts a phase name in words', () => {
    render(
      <BoardTile
        state={stateWith({ scenario: { phase: 'SelectAbilityCardsOrLongRest' } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByTestId('scenario-phase')).toHaveTextContent(
      'Select ability cards or long rest'
    )
  })

  it('shows a dash for a phase that is not known', () => {
    render(
      <BoardTile state={stateWith({ scenario: { phase: null } })} status={null} quiet={false} />
    )

    expect(screen.getByTestId('scenario-phase')).toHaveTextContent('—')
  })

  it('says where the overlay joined a scenario that was already under way', () => {
    render(
      <BoardTile
        state={stateWith({ scenario: { resumedAtRound: 3 } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByText('Joined at round 3')).toBeInTheDocument()
  })

  it('says nothing about joining when the overlay saw the scenario start', () => {
    render(
      <BoardTile
        state={stateWith({ scenario: { resumedAtRound: null } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.queryByText(/Joined at round/)).not.toBeInTheDocument()
  })

  it('marks a finished scenario without changing the round text', () => {
    render(
      <BoardTile
        state={stateWith({ scenario: { round: 9, finished: true } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByText('Scenario finished')).toBeInTheDocument()
    expect(screen.getByTestId('scenario-round')).toHaveTextContent(/^Round 9$/)
  })

  it('lists the monsters by side with how many there are and their health', () => {
    render(
      <BoardTile
        state={stateWith({
          board: {
            hasLive: true,
            monsters: [
              { faction: 'ally', count: 1, health: 4 },
              { faction: 'enemy', count: 3, health: 17 }
            ]
          }
        })}
        status={null}
        quiet={false}
      />
    )

    const enemies = screen.getByRole('row', { name: /Enemies/ })
    expect(within(enemies).getByText('3')).toBeInTheDocument()
    expect(within(enemies).getByText('17')).toBeInTheDocument()
    expect(screen.getByRole('row', { name: /Allies/ })).toBeInTheDocument()
  })

  it('says there are no monsters when the board has none', () => {
    render(
      <BoardTile
        state={stateWith({ board: { hasLive: true, monsters: [] } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByText('No monsters on the board')).toBeInTheDocument()
  })

  it('names the strong and the waning elements in words', () => {
    render(
      <BoardTile
        state={stateWith({
          board: { hasLive: true, strongElements: ['Fire'], waningElements: ['Ice', 'Air'] }
        })}
        status={null}
        quiet={false}
      />
    )

    const strong = screen.getByRole('group', { name: 'Strong elements' })
    expect(within(strong).getByText('Fire')).toBeInTheDocument()
    const waning = screen.getByRole('group', { name: 'Waning elements' })
    expect(within(waning).getByText('Ice')).toBeInTheDocument()
    expect(within(waning).getByText('Air')).toBeInTheDocument()
  })

  it('says no element is infused when there is none', () => {
    render(
      <BoardTile
        state={stateWith({ board: { hasLive: true, strongElements: [], waningElements: [] } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByText('No elements infused')).toBeInTheDocument()
  })

  it('shows no board data, and says so, when the game has no live scenario', () => {
    render(
      <BoardTile
        state={stateWith({ board: { hasLive: false, monsters: [], strongElements: [] } })}
        status={null}
        quiet={false}
      />
    )

    expect(screen.getByText('No scenario running in the game')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('waits for the first snapshot while there is no state, but still reports the host', () => {
    render(<BoardTile state={null} status={statusWith('running')} quiet={false} />)

    expect(screen.getByText('Waiting for the first snapshot from the game.')).toBeInTheDocument()
    expect(screen.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
    expect(screen.queryByTestId('scenario-round')).not.toBeInTheDocument()
  })

  it('has the test id and title of its tile', () => {
    render(<BoardTile state={null} status={null} quiet={false} />)

    expect(screen.getByTestId('tile-board')).toBeInTheDocument()
    expect(screen.getByRole('heading', { level: 2, name: 'Board' })).toBeInTheDocument()
  })
})

describe('BoardTile status line', () => {
  it('waits for the host before the main process has said anything', () => {
    render(<BoardTile state={null} status={null} quiet={false} />)

    const line = screen.getByTestId('host-state')
    expect(line).toHaveTextContent('Waiting for the host…')
    expect(line).toHaveAttribute('data-run-state', 'waiting')
    expect(line).not.toHaveClass('t-status--warn')
  })

  it('warns when the host is restarting', () => {
    render(<BoardTile state={null} status={statusWith('restarting')} quiet={false} />)

    const line = screen.getByTestId('host-state')
    expect(line).toHaveAttribute('data-run-state', 'restarting')
    expect(line).toHaveClass('t-status--warn')
  })

  it('warns that the journal has gone quiet', () => {
    render(<BoardTile state={null} status={statusWith('running')} quiet />)

    const line = screen.getByTestId('host-state')
    expect(line).toHaveTextContent('No new journal lines for over a minute')
    expect(line).toHaveClass('t-status--warn')
  })
})
