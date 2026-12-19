import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import type { RecordFigure } from './recordsText'
import { SupportTile } from './SupportTile'

const tile = fixtureState().tiles.support

describe('SupportTile', () => {
  it('shows shielding, healing, wasted heals, cleanses and tank share for each character', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('4', { selector: '.t-steel' })).toBeInTheDocument()
    expect(within(row).getByText('25', { selector: '.t-moss' })).toBeInTheDocument()
    expect(within(row).getByText('1', { selector: '.t-wasted' })).toBeInTheDocument()
    expect(within(row).getByText('2', { selector: '.t-cleanses' })).toBeInTheDocument()
  })

  it('shows the shield, healing and cleanses others got from a character’s cards in an assist column', () => {
    render(<SupportTile tile={tile} />)

    expect(screen.getByRole('columnheader', { name: 'Assist' })).toBeInTheDocument()
    const sawbones = within(screen.getByRole('row', { name: /Sawbones/ }))
    expect(sawbones.getByText('3', { selector: '.t-assist-shield' })).toHaveClass('t-steel')
    expect(sawbones.getByText('6', { selector: '.t-assist-heal' })).toHaveClass('t-moss')
    expect(sawbones.getByText('1', { selector: '.t-assist-cleanse' })).toHaveClass('t-rose')
    expect(sawbones.getByText(/Shield assist/)).toHaveClass('t-sr')
    expect(sawbones.getByText(/Heal assist/)).toHaveClass('t-sr')
    expect(sawbones.getByText(/Cleanse assist/)).toHaveClass('t-sr')
    const berserker = within(screen.getByRole('row', { name: /Berserker/ }))
    const zeros = berserker.getAllByText('0', {
      selector: '.t-assist-shield, .t-assist-heal, .t-assist-cleanse'
    })
    expect(zeros).toHaveLength(3)
    for (const zero of zeros) expect(zero).toHaveClass('t-muted')
    expect(screen.getByText(/Assist: /)).toHaveTextContent(
      /shield \(blue\), healing \(green\) and cleanses \(pink\) others got from this character’s cards/
    )
  })

  it('shows the assist figures in the order shield, heal, cleanse', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Sawbones/ })
    const figures = [...row.querySelectorAll('[class*="t-assist-"]')]
    expect(figures.map((figure) => figure.textContent)).toEqual([
      'Shield assist 3',
      'Heal assist 6',
      'Cleanse assist 1'
    ])
  })

  it('shows the cleanses in pink', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('2', { selector: '.t-cleanses' })).toHaveClass('t-rose')
  })

  it('shows the cleanses as big and bold as the shielding and healing', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    for (const column of ['.t-steel', '.t-moss', '.t-cleanses']) {
      expect(row.querySelector(`td${column}`)).toHaveClass('t-big')
    }
  })

  it('puts the cleanse column right after healing, then the assist column', () => {
    render(<SupportTile tile={tile} />)

    const headers = screen.getAllByRole('columnheader').map((header) => header.textContent)
    expect(headers.slice(1)).toEqual(['Shield', 'Heal', 'Cleanse', 'Assist', 'Wasted', 'Tank'])
  })

  it('shows the share of hits taken, and under it the damage taken with its share', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('75%')).toBeInTheDocument()
    expect(within(row).getByText('8 damage (67%)')).toBeInTheDocument()
  })

  it('shows dashes for a character no enemy has hit', () => {
    render(<SupportTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Sawbones/ })
    expect(within(row).getByText('—')).toBeInTheDocument()
    expect(within(row).queryByText(/damage \(/)).not.toBeInTheDocument()
  })

  it('says the figures start at the round the game was resumed, and says nothing otherwise', () => {
    const { rerender } = render(<SupportTile tile={tile} resumedAtRound={5} />)
    expect(screen.getByText('Counted from round 5: the game was resumed.')).toBeInTheDocument()

    rerender(<SupportTile tile={tile} resumedAtRound={null} />)
    expect(screen.queryByText(/Counted from round/)).not.toBeInTheDocument()

    rerender(<SupportTile tile={tile} />)
    expect(screen.queryByText(/Counted from round/)).not.toBeInTheDocument()
  })

  it('says there is nothing yet when no one has supported anyone', () => {
    render(<SupportTile tile={{ rows: [] }} />)

    expect(screen.getByText('No shielding, healing or hits yet')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('puts a star beside the shield and the healing of a character who has beaten their best (§4l)', () => {
    const records = fixtureState().tiles.records
    const figure = (stat: string, isNew: boolean): RecordFigure => ({
      stat,
      now: 9,
      best: 7,
      bestScenario: 'S1',
      bestHere: null,
      isNew
    })
    const some = {
      ...records,
      characters: [
        {
          ...records.characters[0],
          figures: [figure('shielded', true), figure('healing', true), figure('damage', true)]
        }
      ]
    }

    render(<SupportTile tile={tile} records={some} />)

    const row = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(row.getByTestId('record-BerserkerID-shielded')).toHaveAttribute(
      'title',
      'New record: 9 (was 7)'
    )
    expect(row.getByTestId('record-BerserkerID-healing')).toBeInTheDocument()
    expect(row.queryByTestId('record-BerserkerID-damage')).not.toBeInTheDocument()
  })

  it('has no stars without records', () => {
    render(<SupportTile tile={tile} />)

    expect(screen.queryByTestId(/^record-/)).not.toBeInTheDocument()
  })

  it('has the test id and title of its tile', () => {
    render(<SupportTile tile={tile} />)

    expect(screen.getByTestId('tile-support')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Support' })).toBeInTheDocument()
  })
})
