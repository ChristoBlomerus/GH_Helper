import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import type { TileSet } from '../../../shared/protocol'
import { fixtureState } from '../../../shared/protocolFixtures'
import { MomentsTile } from './MomentsTile'
import { momentSize, timelineGeometry } from './momentsText'
import type { RecordFigure } from './recordsText'

const tile = fixtureState().tiles.moments

type Moment = TileSet['moments']['all'][number]

const moment = (over: Partial<Moment> = {}): Moment => ({
  kind: 'shield',
  round: 3,
  text: 'A shield took 3 off a hit that would have downed Sawbones',
  size: 6,
  unit: 'health',
  classId: 'SawbonesID',
  ...over
})

describe('MomentsTile', () => {
  it('lists the biggest three in the order the host ranked them, each with its round, its sentence and its size', () => {
    render(<MomentsTile tile={tile} />)

    const rows = within(screen.getByTestId('moments-top')).getAllByTestId('moment-row')
    expect(rows).toHaveLength(3)
    expect(rows[0]).toHaveTextContent('R4')
    expect(rows[0]).toHaveTextContent(
      'Sawbones healed Berserker for 4, which kept them in: Berserker dealt 14 after'
    )
    expect(rows[0]).toHaveTextContent('31.5 points')
    expect(rows[2]).toHaveTextContent('6 health')
  })

  it('sets the newest moment apart where it is one of the three, and does not list it twice', () => {
    render(<MomentsTile tile={tile} />)

    const rows = screen.getAllByTestId('moment-row')
    expect(rows).toHaveLength(3)
    expect(rows.filter((row) => row.classList.contains('moment--new'))).toHaveLength(1)
    expect(rows.find((row) => row.classList.contains('moment--new'))).toHaveTextContent(
      'Inox Guard before it acted'
    )
  })

  it('puts the newest moment first when it is not one of the biggest three', () => {
    const latest = moment({
      round: 9,
      text: 'Round 9 moved the win chance from 40% to 55%',
      kind: 'swing',
      size: 15,
      unit: 'points',
      classId: null
    })

    render(<MomentsTile tile={{ ...tile, newest: latest }} />)

    const rows = screen.getAllByTestId('moment-row')
    expect(rows).toHaveLength(4)
    expect(rows[0]).toHaveClass('moment--new')
    expect(rows[0]).toHaveTextContent('Round 9 moved the win chance')
  })

  describe('records (§4l)', () => {
    const records = fixtureState().tiles.records
    const figure = (stat: string): RecordFigure => ({
      stat,
      now: 9,
      best: 7,
      bestScenario: 'S1',
      bestHere: null,
      isNew: true
    })
    const many = {
      ...records,
      characters: [
        {
          ...records.characters[0],
          figures: [figure('damage'), figure('kills'), figure('healing')]
        }
      ]
    }

    it('says a new record above the moments', () => {
      render(<MomentsTile tile={tile} records={records} />)

      const lines = within(screen.getByTestId('moments-records')).getAllByRole('listitem')
      expect(lines).toHaveLength(1)
      expect(lines[0]).toHaveTextContent('New record: Berserker: Damage dealt 21 (was 18)')
      expect(lines[0]).toHaveClass('moment--new')
    })

    it('gives the tile room for two record lines and points to the Records page for the rest', () => {
      render(<MomentsTile tile={tile} records={many} />)

      const lines = within(screen.getByTestId('moments-records')).getAllByRole('listitem')
      expect(lines).toHaveLength(3)
      expect(lines[2]).toHaveTextContent('and 1 more on the Records page')
    })

    it('lists every new record in the full view', () => {
      render(<MomentsTile tile={tile} records={many} full />)

      const lines = within(screen.getByTestId('moments-records')).getAllByRole('listitem')
      expect(lines).toHaveLength(3)
      expect(lines[2]).toHaveTextContent('Healing landed 9 (was 7)')
    })

    it('says the records even when there are no moments yet', () => {
      render(<MomentsTile tile={{ ...tile, top: [], newest: null, all: [] }} records={records} />)

      expect(screen.getByTestId('moments-records')).toBeInTheDocument()
      expect(screen.getByText('No key moments yet')).toBeInTheDocument()
    })

    it('says nothing about records without any', () => {
      render(<MomentsTile tile={tile} />)

      expect(screen.queryByTestId('moments-records')).not.toBeInTheDocument()
    })
  })

  it('shows no size for a moment that has none, such as an exhaustion', () => {
    const exhausted = moment({
      kind: 'exhaustion',
      text: 'Sawbones was exhausted: out of cards',
      size: 0
    })

    render(
      <MomentsTile
        tile={{ ...tile, top: [exhausted], newest: null, all: [exhausted], series: [] }}
      />
    )

    expect(screen.getByTestId('moment-row')).not.toHaveTextContent('health')
    expect(screen.getByTestId('moment-row')).not.toHaveTextContent('points')
  })

  it('says there are none yet, or why the rules data has not sized them', () => {
    const { rerender } = render(
      <MomentsTile tile={{ ...tile, top: [], newest: null, all: [], series: [] }} />
    )
    expect(screen.getByText('No key moments yet')).toBeInTheDocument()

    rerender(
      <MomentsTile
        tile={{ ...tile, availability: 'loading', top: [], newest: null, all: [], series: [] }}
      />
    )
    expect(screen.getByText('Loading the rules…')).toBeInTheDocument()
  })

  it('says sizes are in health when the rules data is not there to size them in win chance', () => {
    render(<MomentsTile tile={{ ...tile, availability: 'missing' }} />)

    expect(screen.getByText(/Sizes are in health\./)).toBeInTheDocument()
  })

  it('has no timeline in the tile, and the full view has one with every moment marked and listed', () => {
    const { rerender } = render(<MomentsTile tile={tile} />)
    expect(screen.queryByTestId('moments-timeline')).not.toBeInTheDocument()

    rerender(<MomentsTile tile={tile} full />)

    expect(screen.getByTestId('moments-timeline')).toBeInTheDocument()
    expect(screen.getAllByTestId('moment-mark')).toHaveLength(4)
    expect(screen.getAllByTestId('moment-row')).toHaveLength(4)
    expect(
      screen.getByRole('img', { name: /Win chance at the start of each round/ })
    ).toBeInTheDocument()
  })

  it('has no timeline in the full view when the host sent no win chance', () => {
    render(<MomentsTile tile={{ ...tile, series: [] }} full />)

    expect(screen.queryByTestId('moments-timeline')).not.toBeInTheDocument()
    expect(screen.getAllByTestId('moment-row')).toHaveLength(4)
  })
})

describe('momentSize', () => {
  it('says points or health, and nothing for a size of nothing', () => {
    expect(momentSize(moment({ size: 31.5, unit: 'points' }))).toBe('31.5 points')
    expect(momentSize(moment({ size: 6, unit: 'health' }))).toBe('6 health')
    expect(momentSize(moment({ size: 0 }))).toBeNull()
  })
})

describe('timelineGeometry', () => {
  it('breaks the line where a round has no win chance, and a lone round is a dot', () => {
    const geometry = timelineGeometry(
      [
        { round: 1, chance: 0.2 },
        { round: 2, chance: 0.4 },
        { round: 3, chance: null },
        { round: 4, chance: 0.9 }
      ],
      []
    )

    expect(geometry.paths).toHaveLength(2)
    expect(geometry.paths[0].startsWith('M')).toBe(true)
    expect(geometry.paths[0]).toContain('L')
    expect(geometry.paths[1]).toMatch(/^M[\d. ]+ L[\d. ]+$/)
  })

  it('puts a high chance above a low one, 100 percent at the top of the plot', () => {
    const geometry = timelineGeometry(
      [
        { round: 1, chance: 1 },
        { round: 2, chance: 0 }
      ],
      []
    )

    const [top, middle, bottom] = geometry.grid
    expect(top.y).toBeLessThan(middle.y)
    expect(middle.y).toBeLessThan(bottom.y)
    expect(geometry.paths[0]).toBe(
      `M${geometry.left.toFixed(1)} ${top.y.toFixed(1)} L${geometry.right.toFixed(1)} ${bottom.y.toFixed(1)}`
    )
  })

  it('stands two moments of one round side by side, and names only every few rounds when there are many', () => {
    const geometry = timelineGeometry(
      Array.from({ length: 30 }, (_, index) => ({ round: index + 1, chance: 0.5 })),
      [moment({ round: 5 }), moment({ round: 5, kind: 'kill' })]
    )

    expect(geometry.marks[1].x).toBeGreaterThan(geometry.marks[0].x)
    expect(geometry.ticks.length).toBeLessThanOrEqual(12)
    expect(geometry.ticks[0].round).toBe(1)
  })
})
