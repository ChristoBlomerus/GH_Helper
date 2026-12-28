import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { TileSet } from '../../../shared/protocol'
import { fixtureState } from '../../../shared/protocolFixtures'
import { TeamTile } from './TeamTile'

const tile = fixtureState().tiles.team

const line = (
  over: Partial<TileSet['team']['evidence'][number]> = {}
): TileSet['team']['evidence'][number] => ({
  kind: 'element',
  round: 2,
  actor: 'BerserkerID',
  other: 'SawbonesID',
  text: 'Berserker used up fire before Sawbones, whose card could have used it',
  ...over
})

describe('TeamTile', () => {
  it('shows the party’s teamwork and how many turns were judged', () => {
    render(<TeamTile tile={tile} />)

    const party = screen.getByTestId('team-party')
    expect(party).toHaveTextContent('Party teamwork')
    expect(party).toHaveTextContent('80%')
    expect(party).toHaveTextContent('5 turns judged.')
  })

  it('has a row for each character: teamwork, selfish turns, what they helped with, and held back', () => {
    render(<TeamTile tile={tile} />)

    const berserker = within(screen.getByTestId('team-row-BerserkerID'))
    expect(berserker.getByText('75%')).toBeInTheDocument()
    expect(berserker.getByText('1 of 4')).toBeInTheDocument()
    expect(berserker.getByTestId('team-helped-controlledDamage')).toHaveTextContent(
      '3 controlled damage'
    )
    expect(berserker.getByTestId('team-helped-killsBeforeAct')).toHaveTextContent('2 early kills')
    expect(screen.getByTestId('team-worst-BerserkerID')).toHaveTextContent(
      'Round 4: dealt 6 more for itself, and the team gave up 3'
    )
    expect(screen.queryByTestId('team-worst-SawbonesID')).not.toBeInTheDocument() // no selfish turn, no line

    const sawbones = within(screen.getByTestId('team-row-SawbonesID'))
    expect(sawbones.getAllByText('—').length).toBeGreaterThanOrEqual(2) // no teamwork and no selfish figure yet
    expect(sawbones.getByTestId('team-helped-healingGiven')).toHaveTextContent('12 healed')
    expect(sawbones.queryByTestId('team-helped-controlledDamage')).not.toBeInTheDocument() // zero is left out
  })

  it('names the column that holds the count of times a character may have left an ally unable to act', () => {
    render(<TeamTile tile={tile} />)

    expect(screen.getByRole('columnheader', { name: 'Held back' })).toBeInTheDocument()
    expect(
      within(screen.getByTestId('team-row-BerserkerID')).getAllByRole('cell').at(-1)
    ).toHaveTextContent('1')
  })

  it('lists what the journal showed, with its round, and says it is not a verdict', () => {
    render(<TeamTile tile={tile} />)

    const lines = within(screen.getByTestId('team-evidence')).getAllByRole('listitem')
    expect(lines).toHaveLength(1)
    expect(lines[0]).toHaveTextContent('R4')
    expect(lines[0]).toHaveTextContent('may have been left without a target')
    expect(screen.getByText(/not who is at fault/)).toBeInTheDocument()
  })

  it('shows only the latest lines on the tile and says how many are on the page, and the page shows them all', () => {
    const many = { ...tile, evidence: [1, 2, 3, 4, 5].map((round) => line({ round })) }

    const { unmount } = render(<TeamTile tile={many} />)
    const shown = within(screen.getByTestId('team-evidence')).getAllByRole('listitem')
    expect(shown[0]).toHaveTextContent('R3')
    expect(shown.at(-1)).toHaveTextContent('2 earlier on the Team page')
    unmount()

    render(<TeamTile tile={many} full />)
    expect(within(screen.getByTestId('team-evidence')).getAllByRole('listitem')).toHaveLength(5)
  })

  it('lists the judged turns on the page, a selfish one tagged, and not on the tile', () => {
    const { unmount } = render(<TeamTile tile={tile} />)
    expect(screen.queryByTestId('team-turns')).not.toBeInTheDocument()
    unmount()

    render(<TeamTile tile={tile} full />)
    const turns = within(screen.getByTestId('team-turns'))
    expect(turns.getByText('selfish')).toBeInTheDocument()
    expect(turns.getByText('Reckless Offensive top, then Blood Pact bottom')).toBeInTheDocument()
    expect(turns.getByText('Blood Pact top, then Reckless Offensive bottom')).toBeInTheDocument()
    expect(turns.getByText('+1.5')).toBeInTheDocument()
    expect(turns.getByText('−3')).toBeInTheDocument()
  })

  it('shows what a turn gave the character itself, and says when the turn’s aim was not found in the journal', () => {
    render(<TeamTile tile={tile} full />)

    const turns = within(screen.getByTestId('team-turns'))
    expect(turns.getByRole('columnheader', { name: 'For itself' })).toBeInTheDocument()
    const [selfish, other] = turns.getAllByRole('row').slice(1)
    expect(within(selfish).getByText('+6')).toBeInTheDocument()
    expect(within(selfish).getByText('aim not matched')).toBeInTheDocument()
    expect(within(other).queryByText('aim not matched')).not.toBeInTheDocument()
  })

  it('says how many turns are still to be judged, and nothing once they all are', () => {
    const { unmount } = render(<TeamTile tile={tile} />)
    expect(screen.getByTestId('team-pending')).toHaveTextContent('Judging 2 more turns…')
    unmount()

    render(<TeamTile tile={{ ...tile, pending: 0 }} />)
    expect(screen.queryByTestId('team-pending')).not.toBeInTheDocument()
  })

  it('says there is no party yet, and nothing is judged before any turn has been', () => {
    const { unmount } = render(<TeamTile tile={{ ...tile, rows: [] }} />)
    expect(screen.getByText('No party yet')).toBeInTheDocument()
    unmount()

    render(<TeamTile tile={{ ...tile, party: null, judged: 0 }} />)
    expect(screen.getByTestId('team-party')).toHaveTextContent('—')
    expect(screen.getByTestId('team-party')).toHaveTextContent('No turns have been judged yet.')
  })
})
