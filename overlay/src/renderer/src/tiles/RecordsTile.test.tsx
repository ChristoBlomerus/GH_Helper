import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { RecordsTile } from './RecordsTile'

const tile = fixtureState().tiles.records

describe('RecordsTile', () => {
  it('lists the new records of the scenario, a line each', () => {
    render(<RecordsTile tile={tile} />)

    const rows = within(screen.getByTestId('records-new')).getAllByTestId('record-row')
    expect(rows).toHaveLength(1)
    expect(rows[0]).toHaveTextContent('Berserker: Damage dealt 21 (was 18)')
  })

  it('says there are none yet, and how many finished scenarios the figures are set against', () => {
    const none = { ...tile, characters: [{ ...tile.characters[0], figures: [] }] }

    render(<RecordsTile tile={none} />)

    expect(screen.getByText('No new records in this scenario yet')).toBeInTheDocument()
    expect(
      screen.getByText(/Set against 3 finished scenarios of this campaign/)
    ).toBeInTheDocument()
  })

  it('says the first scenario of a campaign sets the bars', () => {
    render(<RecordsTile tile={{ ...tile, played: 0 }} />)

    expect(screen.getByText(/the first one sets the figures to beat/)).toBeInTheDocument()
  })

  it('says records are off when the host was given no folder', () => {
    render(
      <RecordsTile
        tile={{ availability: 'off', campaignKnown: false, played: 0, characters: [] }}
      />
    )

    expect(screen.getByText(/Records are off/)).toBeInTheDocument()
  })

  it('says a journal that names no campaign is kept together as No campaign, and a named one says nothing of it', () => {
    const { rerender } = render(<RecordsTile tile={{ ...tile, campaignKnown: false }} />)
    expect(screen.getByText(/kept together as “No campaign”/)).toBeInTheDocument()

    rerender(<RecordsTile tile={tile} />)

    expect(screen.queryByText(/No campaign/)).not.toBeInTheDocument()
  })

  it('says there is no party yet when records are on and nobody has acted', () => {
    render(
      <RecordsTile tile={{ availability: 'ok', campaignKnown: true, played: 2, characters: [] }} />
    )

    expect(screen.getByText('No party yet')).toBeInTheDocument()
  })

  it('does not table the stats in the tile, only in the full view', () => {
    render(<RecordsTile tile={tile} />)

    expect(screen.queryByTestId('records-BerserkerID')).not.toBeInTheDocument()
  })

  it('tables every stat of every character against its best and the best of the scenario in the full view', () => {
    render(<RecordsTile tile={tile} full />)

    const section = within(screen.getByTestId('records-BerserkerID'))
    const damage = within(section.getByTestId('records-row-damage'))
    expect(damage.getByText('Damage dealt')).toBeInTheDocument()
    const cells = section.getByTestId('records-row-damage').querySelectorAll('td')
    expect(cells[0]).toHaveTextContent('21')
    expect(cells[1]).toHaveTextContent('18')
    expect(cells[1]).toHaveTextContent('scenario-3')
    expect(cells[2]).toHaveTextContent('15')
  })

  it('marks a figure that is a new record and the one that beats the best of this scenario only', () => {
    render(<RecordsTile tile={tile} full />)

    const damage = screen.getByTestId('records-row-damage').querySelectorAll('td')
    expect(damage[0]).toHaveClass('records-table__beaten')
    expect(damage[0]).toHaveTextContent('★')
    expect(damage[2]).toHaveClass('records-table__beaten')
    const kills = screen.getByTestId('records-row-kills').querySelectorAll('td')
    expect(kills[0]).not.toHaveClass('records-table__beaten')
  })

  it('draws a dash where a character has no best yet', () => {
    render(<RecordsTile tile={tile} full />)

    const xp = screen.getByTestId('records-row-xp').querySelectorAll('td')
    expect(xp[1]).toHaveTextContent('–')
    expect(xp[2]).toHaveTextContent('–')
  })
})
