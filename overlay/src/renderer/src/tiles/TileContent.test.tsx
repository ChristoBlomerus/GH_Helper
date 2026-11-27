import { render, screen } from '@testing-library/react'
import { expect, test } from 'vitest'
import { INITIAL_APP_STATUS, type AppStatus } from '../../../shared/appStatus'
import { IDLE_ASK } from '../../../shared/ask'
import { TILE_IDS } from '../../../shared/layout'
import { fixtureAdvice, fixtureState } from '../../../shared/protocolFixtures'
import { TileContent } from './TileContent'

const running: AppStatus = { run: { state: 'running' }, hostMode: 'replay', status: null }

test.each(['damage', 'support', 'pace', 'deck'] as const)(
  'the %s tile waits for the first snapshot, before the host has sent any',
  (id) => {
    render(
      <TileContent id={id} state={null} status={INITIAL_APP_STATUS} quiet={false} ask={IDLE_ASK} />
    )

    expect(screen.getByTestId(`tile-${id}`)).toHaveTextContent(
      'Waiting for the first snapshot from the game.'
    )
  }
)

test.each(TILE_IDS)('shows the %s tile from the state', (id) => {
  render(
    <TileContent id={id} state={fixtureState()} status={running} quiet={false} ask={IDLE_ASK} />
  )

  const tile = screen.getByTestId(`tile-${id}`)
  expect(tile).toBeInTheDocument()
  expect(tile).not.toHaveTextContent('Waiting for the first snapshot')
})

test('the ask tile does not wait for a snapshot, because the question does not need one', () => {
  render(
    <TileContent id="ask" state={null} status={INITIAL_APP_STATUS} quiet={false} ask={IDLE_ASK} />
  )

  const tile = screen.getByTestId('tile-ask')
  expect(tile).toHaveTextContent('Press F10')
  expect(tile).not.toHaveTextContent('Waiting for the first snapshot')
})

test('the ask tile shows the answer it is given, whatever the state', () => {
  render(
    <TileContent
      id="ask"
      state={fixtureState()}
      status={running}
      quiet={false}
      ask={{ phase: 'answered', message: fixtureAdvice() }}
    />
  )

  expect(screen.getByTestId('tile-ask')).toHaveTextContent(
    'Reckless Offensive top, then Blood Pact bottom'
  )
})

test('the board tile also shows the host status and the scenario round', () => {
  render(
    <TileContent id="board" state={fixtureState()} status={running} quiet={false} ask={IDLE_ASK} />
  )

  expect(screen.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  expect(screen.getByTestId('scenario-round')).toHaveTextContent('Round 5')
})

test('the board tile says when the journal has gone quiet', () => {
  render(<TileContent id="board" state={fixtureState()} status={running} quiet ask={IDLE_ASK} />)

  expect(screen.getByTestId('host-state')).toHaveTextContent('No new journal lines')
})

test('the other tiles do not repeat the host status', () => {
  render(
    <TileContent id="pace" state={fixtureState()} status={running} quiet={false} ask={IDLE_ASK} />
  )

  expect(screen.queryByTestId('host-state')).not.toBeInTheDocument()
})
