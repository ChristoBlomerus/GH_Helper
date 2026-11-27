import { render, screen } from '@testing-library/react'
import { expect, it } from 'vitest'
import { Sparkline } from './Sparkline'

it('describes the values and the rounds they belong to for a screen reader', () => {
  render(<Sparkline values={[29, 0, 12]} firstRound={3} label="Effective damage per round" />)

  expect(screen.getByRole('img')).toHaveAccessibleName(
    'Effective damage per round: round 3 29, round 4 0, round 5 12'
  )
})

it('draws a line through the values, the highest touching the top and the lowest the bottom', () => {
  const { container } = render(<Sparkline values={[0, 10, 5]} firstRound={1} label="Damage" />)

  const points = (container.querySelector('polyline')?.getAttribute('points') ?? '')
    .split(' ')
    .map((pair) => pair.split(',').map(Number))
  expect(points).toHaveLength(3)
  const ys = points.map(([, y]) => y)
  expect(ys[1]).toBeLessThan(ys[2]) // 10 is higher up than 5
  expect(ys[2]).toBeLessThan(ys[0]) // and 5 higher than 0
  expect(points[0][0]).toBeLessThan(points[2][0]) // rounds run left to right
})

it('marks the latest round with a dot', () => {
  const { container } = render(<Sparkline values={[1, 2]} firstRound={1} label="Damage" />)

  expect(container.querySelectorAll('circle')).toHaveLength(1)
})

it('shows a single round as one dot, with no line to draw', () => {
  const { container } = render(<Sparkline values={[7]} firstRound={4} label="Damage" />)

  expect(container.querySelectorAll('circle')).toHaveLength(1)
  expect(container.querySelector('polyline')).toBeNull()
})

it('draws a flat line along the bottom when every round was 0', () => {
  const { container } = render(<Sparkline values={[0, 0, 0]} firstRound={1} label="Damage" />)

  const ys = new Set(
    (container.querySelector('polyline')?.getAttribute('points') ?? '')
      .split(' ')
      .map((pair) => pair.split(',')[1])
  )
  expect(ys.size).toBe(1)
})

it('can be given the value that touches the top, so a chance of 50% is drawn half way up', () => {
  const { container } = render(
    <Sparkline values={[0.25, 0.5]} firstRound={1} label="Chance" max={1} />
  )

  const ys = (container.querySelector('polyline')?.getAttribute('points') ?? '')
    .split(' ')
    .map((pair) => Number(pair.split(',')[1]))
  expect(ys[1]).toBe(14) // the middle of the 28 px drawing, with its 3 px padding either side
  expect(ys[0]).toBeGreaterThan(ys[1])
})

it('still grows past a given top when a value is higher', () => {
  const { container } = render(<Sparkline values={[0, 4]} firstRound={1} label="Damage" max={2} />)

  const ys = (container.querySelector('polyline')?.getAttribute('points') ?? '')
    .split(' ')
    .map((pair) => Number(pair.split(',')[1]))
  expect(ys[1]).toBe(3)
})

it('reads values the way the tile writes them', () => {
  render(
    <Sparkline
      values={[0.4, 0.55]}
      firstRound={3}
      label="Win chance by round"
      max={1}
      format={(value) => `${Math.round(value * 100)}%`}
    />
  )

  expect(screen.getByRole('img')).toHaveAccessibleName(
    'Win chance by round: round 3 40%, round 4 55%'
  )
})

it('draws nothing when there are no rounds', () => {
  const { container } = render(<Sparkline values={[]} firstRound={1} label="Damage" />)

  expect(container.querySelector('svg')).toBeNull()
})
