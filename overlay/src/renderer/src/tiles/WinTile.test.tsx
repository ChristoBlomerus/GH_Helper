import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { fixtureState } from '../../../shared/protocolFixtures'
import { WinTile } from './WinTile'

const tile = fixtureState().tiles.win

describe('WinTile', () => {
  it('shows the chance of winning as a whole percent, large, in amber in the middle', () => {
    render(<WinTile tile={tile} />)

    expect(screen.getByText('61%', { selector: '.t-win-chance' })).toHaveClass('t-amber')
  })

  it('shows a chance under 25% in danger red and over 75% in green', () => {
    const { rerender } = render(<WinTile tile={{ ...tile, chance: 0.2 }} />)
    expect(screen.getByText('20%', { selector: '.t-win-chance' })).toHaveClass('t-blood')

    rerender(<WinTile tile={{ ...tile, chance: 0.8 }} />)
    expect(screen.getByText('80%', { selector: '.t-win-chance' })).toHaveClass('t-moss')

    rerender(<WinTile tile={{ ...tile, chance: 0.25 }} />)
    expect(screen.getByText('25%', { selector: '.t-win-chance' })).toHaveClass('t-amber')
  })

  it('draws the chance at each round start, from a fixed scale', () => {
    render(<WinTile tile={tile} />)

    expect(screen.getByRole('img')).toHaveAccessibleName(
      'Win chance at the start of each round: round 3 40%, round 4 55%, round 5 61%'
    )
  })

  it('draws no line before there is a history', () => {
    render(<WinTile tile={{ ...tile, byRound: [] }} />)

    expect(screen.queryByRole('img')).not.toBeInTheDocument()
  })

  it('lists each objective by name with its progress and detail', () => {
    render(<WinTile tile={tile} />)

    const kill = screen.getByRole('row', { name: /Kill all enemies/ })
    expect(within(kill).getByTestId('objective-bar')).toHaveStyle({ width: '37.5%' })
    const reach = screen.getByRole('row', { name: /Reach round/ })
    expect(within(reach).getByText('round 5 of 12')).toBeInTheDocument()
  })

  it('marks an objective that loses the scenario, and one that is optional', () => {
    render(<WinTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Reach round/ })).getByText('lose')
    ).toBeInTheDocument()
    expect(
      within(screen.getByRole('row', { name: /Loot/ })).getByText('optional')
    ).toBeInTheDocument()
    expect(
      within(screen.getByRole('row', { name: /Kill all enemies/ })).queryByText('lose')
    ).not.toBeInTheDocument()
  })

  it('says when an objective has no estimate', () => {
    render(<WinTile tile={tile} />)

    expect(
      within(screen.getByRole('row', { name: /Loot/ })).getByText('no estimate')
    ).toBeInTheDocument()
  })

  it('marks a finished objective as done', () => {
    const done = { ...tile, objectives: [{ ...tile.objectives[0], complete: true, progress: 1 }] }
    render(<WinTile tile={done} />)

    expect(
      within(screen.getByRole('row', { name: /Kill all enemies/ })).getByText('done')
    ).toBeInTheDocument()
  })

  it('says in a sentence what the number rests on', () => {
    render(<WinTile tile={tile} />)

    const drivers = screen.getByTestId('win-drivers')
    expect(drivers).toHaveTextContent(/Needs about 38 enemy health/)
    expect(drivers).toHaveTextContent(/the party deals about 11\.\d a round, so about 4 rounds/)
    expect(drivers).toHaveTextContent(/cards last about 5\.5 rounds \(Sawbones’s cards first\)/)
  })

  it('says when the party cannot finish in time', () => {
    const late = { ...tile, drivers: { ...tile.drivers!, roundsNeeded: null } }
    render(<WinTile tile={late} />)

    expect(screen.getByTestId('win-drivers')).toHaveTextContent(/cannot finish in time/)
  })

  it('says how many rounds are left to survive', () => {
    const survive = {
      ...tile,
      drivers: { ...tile.drivers!, damageNeeded: null, roundsToSurvive: 8, roundsNeeded: null }
    }
    render(<WinTile tile={survive} />)

    expect(screen.getByTestId('win-drivers')).toHaveTextContent(
      /Needs the party to last 8 more rounds/
    )
  })

  it.each([
    ['health', /health lasts about 5\.5 rounds \(Sawbones falls first\)/],
    ['characters', /enough characters fall in about 5\.5 rounds/],
    ['deadline', /a round limit ends it in 5\.5 rounds/]
  ])('names a %s limit', (limitKind, text) => {
    render(<WinTile tile={{ ...tile, drivers: { ...tile.drivers!, limitKind } }} />)

    expect(screen.getByTestId('win-drivers')).toHaveTextContent(text)
  })

  it('says nothing limits the party when the race has no end in sight', () => {
    render(<WinTile tile={{ ...tile, drivers: { ...tile.drivers!, roundsLeft: 99 } }} />)

    expect(screen.getByTestId('win-drivers')).toHaveTextContent(/nothing limits it/)
  })

  it('says the objectives are assumed when the journal does not list them', () => {
    render(<WinTile tile={{ ...tile, objectivesKnown: false }} />)

    expect(screen.getByText(/Objectives assumed: kill all enemies/)).toHaveClass('t-note')
  })

  it('does not say so when the objectives are known', () => {
    render(<WinTile tile={tile} />)

    expect(screen.queryByText(/Objectives assumed/)).not.toBeInTheDocument()
  })

  it('shows the objectives but no chance when some of them cannot be judged', () => {
    render(<WinTile tile={{ ...tile, availability: 'unmodelled', chance: null, drivers: null }} />)

    expect(document.querySelector('.t-win-chance')).toBeNull()
    expect(screen.getByText(/no estimate for this scenario’s objectives/i)).toBeInTheDocument()
    expect(screen.getByRole('row', { name: /Kill all enemies/ })).toBeInTheDocument()
  })

  it('says how a finished scenario ended', () => {
    const { rerender } = render(
      <WinTile tile={{ ...tile, availability: 'over', chance: 1, result: 'win' }} />
    )
    expect(screen.getByText('Won', { selector: '.t-win-chance' })).toHaveClass('t-moss')

    rerender(<WinTile tile={{ ...tile, availability: 'over', chance: 0, result: 'lose' }} />)
    expect(screen.getByText('Lost', { selector: '.t-win-chance' })).toHaveClass('t-blood')
  })

  it('says the party surrendered, without calling it a loss or a win', () => {
    render(<WinTile tile={{ ...tile, availability: 'over', chance: null, result: 'resign' }} />)

    const headline = screen.getByText('Surrendered', { selector: '.t-win-chance' })
    expect(headline).not.toHaveClass('t-blood')
    expect(headline).not.toHaveClass('t-moss')
    expect(screen.queryByText('Lost')).toBeNull()
  })

  it.each([
    ['no-live', /Waiting for the first snapshot/],
    ['loading', /Loading the rules/],
    ['missing', /rules export was not found/],
    ['failed', /could not be read/]
  ])('says why there is no chance when it is %s', (availability, text) => {
    render(
      <WinTile tile={{ ...tile, availability, chance: null, objectives: [], drivers: null }} />
    )

    expect(screen.getByText(text)).toBeInTheDocument()
    expect(screen.queryByRole('table')).not.toBeInTheDocument()
  })

  it('says the number is an estimate and what it leaves out', () => {
    render(<WinTile tile={tile} />)

    expect(screen.getByText(/An estimate from a damage race/)).toBeInTheDocument()
    expect(screen.getByText(/before shields/)).toBeInTheDocument()
  })

  it('has the Win chance title and test id', () => {
    render(<WinTile tile={tile} />)

    expect(screen.getByTestId('tile-win')).toBeInTheDocument()
    expect(screen.getByRole('heading', { name: 'Win chance' })).toBeInTheDocument()
  })
})
