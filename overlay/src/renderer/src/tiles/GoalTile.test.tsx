import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { TileSet } from '../../../shared/protocol'
import { fixtureState } from '../../../shared/protocolFixtures'
import { GoalTile } from './GoalTile'
import { goalCell } from './goalText'

const tile = fixtureState().tiles.goal

describe('goalCell', () => {
  it('writes each unit the way its column says, and a dash for what is not known', () => {
    expect(goalCell(3, 'signed')).toBe('+3')
    expect(goalCell(-2, 'signed')).toBe('−2')
    expect(goalCell(0, 'signed')).toBe('0')
    expect(goalCell(0.75, 'percent')).toBe('75%')
    expect(goalCell(4, 'round')).toBe('round 4')
    expect(goalCell(7, 'count')).toBe('7')
    expect(goalCell(7, 'a unit the overlay has not heard of')).toBe('7')
    expect(goalCell(null, 'signed')).toBe('—')
  })
})

describe('GoalTile', () => {
  it('draws a group for each objective, with its title, its note and a column for each figure', () => {
    render(<GoalTile tile={tile} />)

    const reach = within(screen.getByTestId('goal-reach'))
    expect(reach.getByRole('heading', { name: 'Get to the goal' })).toBeInTheDocument()
    expect(reach.getByText(/2 of 4 at the goal\./)).toBeInTheDocument()
    expect(reach.getAllByRole('columnheader').map((header) => header.textContent)).toEqual([
      'Character',
      'Hexes gained',
      'Hexes to go',
      'Reached on'
    ])
    expect(
      within(screen.getByTestId('goal-kill')).getByRole('heading', { name: 'Kill all enemies' })
    ).toBeInTheDocument()
  })

  it('shows a gain with its sign, a character at the goal as 0 to go, the round it got there, and a dash for a round it never reached', () => {
    render(<GoalTile tile={tile} />)

    expect(screen.getByTestId('goal-reach-BerserkerID-gained')).toHaveTextContent('+6')
    expect(screen.getByTestId('goal-reach-BerserkerID-togo')).toHaveTextContent('0')
    expect(screen.getByTestId('goal-reach-BerserkerID-round')).toHaveTextContent('round 4')
    expect(screen.getByTestId('goal-reach-SawbonesID-gained')).toHaveTextContent('−1')
    expect(screen.getByTestId('goal-reach-SawbonesID-round')).toHaveTextContent('—')
    expect(screen.getByTestId('goal-reach-SawbonesID-round')).toHaveClass('t-muted')
  })

  it('shows a share as a percent, and marks a summon', () => {
    render(<GoalTile tile={tile} />)

    expect(screen.getByTestId('goal-kill-BerserkerID-share')).toHaveTextContent('90%')
    expect(screen.getByTestId('goal-kill-BeastTyrantBearID-damage')).toHaveTextContent('2')
    expect(within(screen.getByTestId('goal-kill')).getByText('summon')).toBeInTheDocument()
  })

  it('says a goal that is not revealed yet, with no table to read it off', () => {
    const hidden: TileSet['goal'] = {
      availability: 'ok',
      groups: [
        {
          kind: 'reach',
          title: 'Get to the goal',
          note: 'The goal is not revealed yet.',
          columns: [{ key: 'gained', label: 'Hexes gained', unit: 'signed' }],
          rows: []
        }
      ]
    }

    render(<GoalTile tile={hidden} />)

    expect(screen.getByText('The goal is not revealed yet.')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('says why there is nothing to show: no snapshot yet, or no figures for this goal', () => {
    const { rerender } = render(<GoalTile tile={{ availability: 'no-live', groups: [] }} />)
    expect(screen.getByText('Waiting for the first snapshot of the scenario')).toBeInTheDocument()

    rerender(<GoalTile tile={{ availability: 'no-goal', groups: [] }} />)
    expect(screen.getByText('No figures for this scenario’s goal yet')).toBeInTheDocument()
  })

  it('treats a row with fewer cells than columns as dashes rather than failing', () => {
    const short: TileSet['goal'] = {
      availability: 'ok',
      groups: [
        {
          kind: 'loot',
          title: 'Loot',
          note: null,
          columns: [
            { key: 'loot', label: 'Loot taken', unit: 'count' },
            { key: 'extra', label: 'Extra', unit: 'count' }
          ],
          rows: [{ id: 'AxeID', name: 'Axe', isSummon: false, cells: [2] }]
        }
      ]
    }

    render(<GoalTile tile={short} />)

    expect(screen.getByTestId('goal-loot-AxeID-loot')).toHaveTextContent('2')
    expect(screen.getByTestId('goal-loot-AxeID-extra')).toHaveTextContent('—')
  })
})
