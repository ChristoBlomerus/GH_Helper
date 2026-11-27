import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { DamageTile } from './DamageTile'

const tile = fixtureState().tiles.damage

describe('DamageTile', () => {
  it('shows each character’s damage, overkill share, kills, early kills and conversion', () => {
    render(<DamageTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Berserker/ })
    expect(within(row).getByText('18')).toBeInTheDocument()
    expect(within(row).getByText('31%')).toBeInTheDocument() // overkill share 0.3077
    expect(within(row).getByText('2', { selector: '.t-kills' })).toBeInTheDocument()
    expect(within(row).getAllByText('100%')).toHaveLength(2) // early kills and conversion
  })

  it('shows a dash where there is nothing to divide yet', () => {
    render(<DamageTile tile={tile} />)

    const row = screen.getByRole('row', { name: /Sawbones/ })
    expect(within(row).getAllByText('—').length).toBeGreaterThanOrEqual(3)
  })

  it('shows the damage others dealt with a character’s cards in an assist column', () => {
    render(<DamageTile tile={tile} />)

    expect(screen.getByRole('columnheader', { name: 'Assist' })).toBeInTheDocument()
    const sawbones = within(screen.getByRole('row', { name: /Sawbones/ }))
    expect(sawbones.getByText('5', { selector: '.t-assist' })).toBeInTheDocument()
    expect(sawbones.getByText('5', { selector: '.t-assist' })).toHaveClass('t-amber')
    const berserker = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(berserker.getByText('0', { selector: '.t-assist' })).not.toHaveClass('t-amber')
    expect(screen.getByText(/Assist: /)).toHaveTextContent(
      /others dealt with this character’s cards/
    )
  })

  it('puts the assist column after kills, before the early-kill share', () => {
    render(<DamageTile tile={tile} />)

    const headers = screen.getAllByRole('columnheader').map((header) => header.textContent)
    expect(headers.slice(1)).toEqual([
      'Damage',
      'Over',
      'Kills',
      'Assist',
      'Early',
      'Conv.',
      'Luck'
    ])
  })

  it('shows luck with its sign and how many attacks it covers, in the colour of good or bad', () => {
    const { container } = render(<DamageTile tile={tile} />)

    const lucky = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(lucky.getByText('+1.5')).toHaveClass('t-moss')
    expect(lucky.getByText('4 attacks')).toBeInTheDocument()
    const unlucky = within(screen.getByRole('row', { name: /Sawbones/ }))
    expect(unlucky.getByText('−2')).toHaveClass('t-blood')
    expect(unlucky.getByText('2 attacks')).toBeInTheDocument()
    expect(container.querySelectorAll('.t-luck')).toHaveLength(3)
  })

  it('shows a dash for luck when no attack could be judged, and says "1 attack" for one', () => {
    const rows = tile.rows.map((row) =>
      row.id === 'BerserkerID' ? { ...row, luck: 0.04, luckAttacks: 1 } : row
    )
    render(<DamageTile tile={{ ...tile, rows }} />)

    const bear = within(screen.getByRole('row', { name: /Bear/ }))
    expect(bear.getByText('—', { selector: '.t-luck' })).toBeInTheDocument()
    const berserker = within(screen.getByRole('row', { name: /Berserker/ }))
    expect(berserker.getByText('0', { selector: '.t-luck' })).toBeInTheDocument()
    expect(berserker.getByText('1 attack')).toBeInTheDocument()
  })

  it('explains luck in the footnote, because the tiles have no mouse for a tooltip', () => {
    render(<DamageTile tile={tile} />)

    expect(screen.getByText(/Luck: /)).toHaveTextContent(/above the deck’s average/)
  })

  it('marks a hero’s summon as one', () => {
    render(<DamageTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Bear/ })).getByText('summon')
    ).toBeInTheDocument()
  })

  it('draws the damage bar to scale: the widest row is full, with the overkill as a striped tail', () => {
    const { container } = render(<DamageTile tile={tile} />)

    const berserker = screen.getByRole('row', { name: /Berserker/ })
    const fill = berserker.querySelector<HTMLElement>('.t-bar__fill')
    const over = berserker.querySelector<HTMLElement>('.t-bar__over')
    expect(parseFloat(fill?.style.width ?? '')).toBeCloseTo((18 / 26) * 100, 2)
    expect(parseFloat(over?.style.width ?? '')).toBeCloseTo((8 / 26) * 100, 2)
    // The bars are decoration for the figures beside them.
    expect(container.querySelector('.t-bar')?.getAttribute('aria-hidden')).toBe('true')
  })

  it('shows the party’s damage per round as a sparkline', () => {
    render(<DamageTile tile={tile} />)

    expect(screen.getByRole('img')).toHaveAccessibleName(
      'Party effective damage per round: round 3 29, round 4 0, round 5 12'
    )
  })

  it('says the figures start at the round the game was resumed, and says nothing otherwise', () => {
    const { rerender } = render(<DamageTile tile={tile} resumedAtRound={5} />)
    expect(screen.getByText('Counted from round 5: the game was resumed.')).toBeInTheDocument()

    rerender(<DamageTile tile={tile} resumedAtRound={null} />)
    expect(screen.queryByText(/Counted from round/)).not.toBeInTheDocument()

    rerender(<DamageTile tile={tile} />)
    expect(screen.queryByText(/Counted from round/)).not.toBeInTheDocument()
  })

  it('says there is no damage yet, with no table, when nothing has been dealt', () => {
    render(<DamageTile tile={{ rows: [], firstRound: 0, byRound: [] }} />)

    expect(screen.getByText('No damage yet')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('also says so when the characters are listed but have dealt nothing', () => {
    const idle = { ...tile, rows: tile.rows.slice(2), byRound: [0] }

    render(<DamageTile tile={idle} />)

    expect(screen.getByText('No damage yet')).toBeInTheDocument()
  })

  it('has the test id and title of its tile', () => {
    render(<DamageTile tile={tile} />)

    expect(screen.getByTestId('tile-damage')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Damage' })).toBeInTheDocument()
  })
})
