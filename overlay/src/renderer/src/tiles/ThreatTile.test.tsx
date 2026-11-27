import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { ThreatTile } from './ThreatTile'

const tile = fixtureState().tiles.threat

describe('ThreatTile', () => {
  it('shows health, expected damage and the chances of being hit and going down for each character', () => {
    render(<ThreatTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('9', { selector: '.t-hp' })).toBeInTheDocument()
    expect(within(row).getByText('6.3', { selector: '.t-expected' })).toBeInTheDocument()
    expect(within(row).getByText('94%', { selector: '.t-hit' })).toBeInTheDocument()
    expect(within(row).getByText('19%', { selector: '.t-down' })).toBeInTheDocument()
  })

  it('names the monsters behind the damage under the character, most damaging first', () => {
    render(<ThreatTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('Inox Guard 4.5, Hound 1.8')).toHaveClass('t-sub')
  })

  it('marks a character who is likely to go down', () => {
    const risky = {
      ...tile,
      rows: [{ ...tile.rows[0], chanceDown: 0.25 }, { ...tile.rows[1] }]
    }
    render(<ThreatTile tile={risky} />)

    expect(screen.getByText('25%', { selector: '.t-down' })).toHaveClass('t-blood')
    expect(screen.getAllByText('0%', { selector: '.t-down' })[0]).not.toHaveClass('t-blood')
  })

  it('does not alarm for a character who is only a little at risk', () => {
    render(<ThreatTile tile={tile} />)

    expect(screen.getByText('19%', { selector: '.t-down' })).not.toHaveClass('t-blood')
  })

  it('shows a character nothing can reach as safe, in the muted colour', () => {
    render(<ThreatTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Bear/ })
    expect(within(row).getByText('0', { selector: '.t-expected' })).toHaveClass('t-muted')
    expect(within(row).getByText('0%', { selector: '.t-hit' })).toBeInTheDocument()
  })

  it('tags a summon', () => {
    render(<ThreatTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Bear/ })).getByText('summon')
    ).toBeInTheDocument()
  })

  it('says how many monsters are still to act, and what the numbers leave out', () => {
    render(<ThreatTile tile={tile} />)

    expect(screen.getByText(/4 monsters still to act/)).toBeInTheDocument()
    expect(screen.getByText(/before shields/)).toBeInTheDocument()
  })

  it('warns when some of the monsters’ cards could not be modelled', () => {
    render(<ThreatTile tile={tile} />)

    expect(screen.getByText(/88% of the cards/)).toHaveClass('t-note--warn')
  })

  it('does not warn when every card was modelled', () => {
    render(<ThreatTile tile={{ ...tile, modelledShare: 1 }} />)

    expect(screen.queryByText(/of the cards/)).not.toBeInTheDocument()
  })

  it('says so when no monster is left to act this round', () => {
    render(<ThreatTile tile={{ ...tile, acting: 0, modelledShare: 1 }} />)

    expect(screen.getByText('No monsters left to act this round')).toBeInTheDocument()
  })

  it.each([
    ['no-live', /Waiting for the first snapshot/],
    ['no-map', /board/],
    ['loading', /Loading the rules/],
    ['missing', /rules export was not found/],
    ['failed', /could not be read/]
  ])('says why there is no forecast when it is %s', (availability, text) => {
    render(<ThreatTile tile={{ ...tile, availability, rows: [] }} />)

    expect(screen.getByText(text)).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('has the Threat title and test id', () => {
    render(<ThreatTile tile={tile} />)

    expect(screen.getByTestId('tile-threat')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Threat' })).toBeInTheDocument()
  })
})
