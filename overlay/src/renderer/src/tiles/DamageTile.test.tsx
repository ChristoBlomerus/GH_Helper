import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { DamageTile } from './DamageTile'
import type { RecordFigure } from './recordsText'

const tile = fixtureState().tiles.damage

describe('DamageTile', () => {
  it('shows each character’s damage, overkill share, kills, early kills and conversion', () => {
    render(<DamageTile tile={tile} />)

    const row = screen.getByRole('row', { name: /^Berserker(?! total)/ })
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
    const berserker = within(screen.getByRole('row', { name: /^Berserker(?! total)/ }))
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

    const lucky = within(screen.getByRole('row', { name: /^Berserker(?! total)/ }))
    expect(lucky.getByText('+1.5')).toHaveClass('t-moss')
    expect(lucky.getByText('4 attacks')).toBeInTheDocument()
    const unlucky = within(screen.getByRole('row', { name: /Sawbones/ }))
    expect(unlucky.getByText('−2')).toHaveClass('t-blood')
    expect(unlucky.getByText('2 attacks')).toBeInTheDocument()
    expect(container.querySelectorAll('.t-luck')).toHaveLength(4) // the total row has luck too
  })

  it('shows a dash for luck when no attack could be judged, and says "1 attack" for one', () => {
    const rows = tile.rows.map((row) =>
      row.id === 'BerserkerID' ? { ...row, luck: 0.04, luckAttacks: 1 } : row
    )
    render(<DamageTile tile={{ ...tile, rows }} />)

    const bear = within(screen.getByRole('row', { name: /Bear/ }))
    expect(bear.getByText('—', { selector: '.t-luck' })).toBeInTheDocument()
    const berserker = within(screen.getByRole('row', { name: /^Berserker(?! total)/ }))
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

    const berserker = screen.getByRole('row', { name: /^Berserker(?! total)/ })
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
    render(
      <DamageTile tile={{ rows: [], firstRound: 0, byRound: [], conditions: [], taken: [] }} />
    )

    expect(screen.getByText('No damage yet')).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  describe('Poison and Wound (§4i)', () => {
    const poisoner = { ...tile.conditions[0], id: 'BerserkerID', name: 'Berserker' }
    const wounder = { ...tile.conditions[1], id: 'BerserkerID', name: 'Berserker' }
    const withConditions = { ...tile, conditions: [poisoner, wounder] }

    it('gives the applier’s row a second line of what its Poison and Wound did', () => {
      render(<DamageTile tile={withConditions} />)

      const berserker = within(screen.getByRole('row', { name: /^Berserker(?! total)/ }))
      expect(berserker.getByText('of which Poison 23 · Wound 6')).toBeInTheDocument()
    })

    it('leaves the second line out when they did nothing, and for a character who applied none', () => {
      const idle = {
        ...withConditions,
        conditions: [
          { ...poisoner, damage: 0 },
          { ...wounder, damage: 0 }
        ]
      }
      render(<DamageTile tile={idle} />)

      expect(screen.queryByText(/of which/)).not.toBeInTheDocument()
    })

    it('shows the ledger only in the full view', () => {
      const { rerender } = render(<DamageTile tile={withConditions} />)
      expect(screen.queryByTestId('damage-conditions')).not.toBeInTheDocument()

      rerender(<DamageTile tile={withConditions} full />)
      expect(screen.getByTestId('damage-conditions')).toBeInTheDocument()
    })

    it('lists a row for each applier and condition with what was put on, the rounds, the damage, a round and the cures', () => {
      render(<DamageTile tile={withConditions} full />)

      const rows = within(screen.getByTestId('damage-conditions')).getAllByRole('row').slice(1)
      expect(
        rows.map((row) =>
          within(row)
            .getAllByRole('cell')
            .map((cell) => cell.textContent)
        )
      ).toEqual([
        ['9', '21', '23', '1.1', '1'],
        ['4', '7', '6', '0.9', '0']
      ])
      expect(within(rows[0]).getByText('Poison')).toBeInTheDocument()
      expect(within(rows[1]).getByText('Wound')).toBeInTheDocument()
    })

    it('shows what the monsters’ conditions did to your side as a section of its own', () => {
      render(<DamageTile tile={tile} full />)

      const taken = screen.getByTestId('damage-taken')
      expect(within(taken).getByText('Hound Elite')).toBeInTheDocument()
      expect(within(taken).getByText('2', { selector: '.t-amber' })).toBeInTheDocument()
    })

    it('has no ledger and no note when no condition did anything', () => {
      render(<DamageTile tile={{ ...tile, conditions: [], taken: [] }} full />)

      expect(screen.queryByTestId('damage-conditions')).not.toBeInTheDocument()
      expect(screen.queryByTestId('damage-taken')).not.toBeInTheDocument()
      expect(screen.queryByText(/already in the figures above/)).not.toBeInTheDocument()
    })
  })

  it('also says so when the characters are listed but have dealt nothing', () => {
    const idle = { ...tile, rows: tile.rows.slice(2), byRound: [0] }

    render(<DamageTile tile={idle} />)

    expect(screen.getByText('No damage yet')).toBeInTheDocument()
  })

  describe('records (§4l)', () => {
    const records = fixtureState().tiles.records
    const figure = (stat: string, isNew: boolean): RecordFigure => ({
      stat,
      now: 9,
      best: 7,
      bestScenario: 'S1',
      bestHere: null,
      isNew
    })
    const withFigures = (figures: RecordFigure[]): typeof records => ({
      ...records,
      characters: [{ ...records.characters[0], figures }]
    })

    it('puts a star beside the damage of a character who has beaten their best, saying what it beat', () => {
      render(<DamageTile tile={tile} records={records} />)

      const star = screen.getByTestId('record-BerserkerID-damage')
      expect(star).toHaveAttribute('title', 'New record: 21 (was 18)')
      expect(within(screen.getByRole('row', { name: /^Berserker(?! total)/ })).getByText('★')).toBe(
        star.firstElementChild
      )
    })

    it('puts a star beside the kills too when they are the record', () => {
      render(
        <DamageTile
          tile={tile}
          records={withFigures([figure('damage', false), figure('kills', true)])}
        />
      )

      expect(screen.getByTestId('record-BerserkerID-kills')).toBeInTheDocument()
      expect(screen.queryByTestId('record-BerserkerID-damage')).not.toBeInTheDocument()
    })

    it('has no stars for a character the records do not list, or without records', () => {
      const { rerender } = render(<DamageTile tile={tile} records={records} />)
      expect(screen.queryByTestId('record-SawbonesID-damage')).not.toBeInTheDocument()

      rerender(<DamageTile tile={tile} />)

      expect(screen.queryByTestId(/^record-/)).not.toBeInTheDocument()
    })
  })

  describe('summons and controlled monsters under their character (§4n)', () => {
    const grouped = {
      ...tile,
      rows: [
        ...tile.rows.slice(0, 2),
        {
          ...tile.rows[1],
          id: 'LivingBonesID',
          name: 'Living Bones',
          kind: 'controlled' as const,
          owner: 'BerserkerID'
        },
        ...tile.rows.slice(2)
      ]
    }

    it('indents a summon or a controlled monster under its character and tags what it is', () => {
      render(<DamageTile tile={grouped} />)

      const bear = screen.getByRole('row', { name: /^Bear/ })
      const bones = screen.getByRole('row', { name: /^Living Bones/ })
      expect(bear).toHaveClass('t-row--sub')
      expect(bear.querySelector('.t-tag')).toHaveTextContent('summon')
      expect(bones).toHaveClass('t-row--sub')
      expect(bones.querySelector('.t-tag')).toHaveTextContent('controlled')
      expect(screen.getByRole('row', { name: /^Berserker(?! total)/ })).not.toHaveClass(
        't-row--sub'
      )
    })

    it('closes a group with a total row, bold and ruled, with no bar', () => {
      render(<DamageTile tile={grouped} />)

      const total = screen.getByRole('row', { name: /^Berserker total/ })
      expect(total).toHaveClass('t-row--total')
      expect(within(total).getByText('19')).toBeInTheDocument()
      expect(total.querySelector('.t-bar')).toBeNull()
      expect(total.querySelector('.t-tag')).toBeNull()
    })

    it('scales the bars to the rows that are not totals, so a total does not shrink them', () => {
      render(<DamageTile tile={grouped} />)

      const bar = screen.getByRole('row', { name: /^Berserker(?! total)/ }).querySelector('.t-bar')
      const share = (part: string): number =>
        parseFloat(bar?.querySelector<HTMLElement>(part)?.style.width ?? '0')
      // The widest row: what removed health and the overkill together fill the bar.
      expect(share('.t-bar__fill') + share('.t-bar__over')).toBeCloseTo(100, 3)
    })

    it('keeps the stars on the character’s own row, not on its total', () => {
      const records = {
        availability: 'ok',
        campaignKnown: true,
        played: 3,
        characters: [
          {
            classId: 'BerserkerID',
            name: 'Berserker',
            figures: [
              {
                stat: 'damage',
                now: 21,
                best: 18,
                bestScenario: 'scenario-3',
                bestHere: 15,
                isNew: true
              }
            ]
          }
        ]
      } as const
      render(<DamageTile tile={grouped} records={records as never} />)

      const total = screen.getByRole('row', { name: /^Berserker total/ })
      expect(total.querySelector('[data-testid^="record-"]')).toBeNull()
      expect(
        screen
          .getByRole('row', { name: /^Berserker(?! total)/ })
          .querySelector('[data-testid^="record-"]')
      ).not.toBeNull()
    })

    it('explains the total in the footnote only while there is one', () => {
      const { container, rerender } = render(<DamageTile tile={tile} />)
      expect(container.querySelector('.t-foot')).toHaveTextContent('Total: a character with')

      rerender(
        <DamageTile tile={{ ...tile, rows: tile.rows.filter((row) => row.kind !== 'total') }} />
      )
      expect(container.querySelector('.t-foot')).not.toHaveTextContent('Total: a character with')
    })
  })

  it('has the test id and title of its tile', () => {
    render(<DamageTile tile={tile} />)

    expect(screen.getByTestId('tile-damage')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Damage' })).toBeInTheDocument()
  })
})
