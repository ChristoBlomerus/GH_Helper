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

  it('says why the chance is what it is, in the three lines the host wrote', () => {
    render(<WinTile tile={tile} />)

    const why = screen.getByTestId('win-why')
    expect(within(why).getAllByRole('listitem')).toHaveLength(3)
    expect(why).toHaveTextContent(/Needs 38 enemy health; the party deals 11\.3 a round/)
    expect(why).toHaveTextContent(/Cards run out first for the Sawbones \(3\.5 rounds\)/)
    expect(within(why).getByText(/\+21% since round 4/)).toHaveClass('t-moss')
  })

  it('shows a fall in the chance in danger red and leaves the line out when it did not move', () => {
    const fell = { ...tile, why: { ...tile.why!, change: '-12% since round 3: the board changed' } }
    const { rerender } = render(<WinTile tile={fell} />)
    expect(screen.getByText(/-12% since round 3/)).toHaveClass('t-blood')

    rerender(<WinTile tile={{ ...tile, why: { ...tile.why!, change: null } }} />)
    expect(within(screen.getByTestId('win-why')).getAllByRole('listitem')).toHaveLength(2)
  })

  it('lists what would raise the chance, each with its gain as a whole percent', () => {
    render(<WinTile tile={tile} />)

    const levers = screen.getByTestId('win-levers')
    expect(levers).toHaveTextContent('To raise it:')
    const items = within(levers).getAllByRole('listitem')
    expect(items.map((item) => item.textContent)).toEqual([
      '+9%Kill the Bandit Guard (9 health)',
      '+5%One more round of cards for the Sawbones: a rest in time, or a card fewer lost',
      '+2%One more damage a round from the Berserker'
    ])
  })

  it('leaves the lever list out when nothing would add a whole percent', () => {
    render(<WinTile tile={{ ...tile, levers: [] }} />)

    expect(screen.queryByTestId('win-levers')).not.toBeInTheDocument()
    expect(screen.queryByText(/To raise it/)).not.toBeInTheDocument()
  })

  it('shows no reasons and no levers once the scenario is over', () => {
    render(<WinTile tile={{ ...tile, availability: 'over', chance: 1, result: 'win' }} />)

    expect(screen.queryByTestId('win-why')).not.toBeInTheDocument()
    expect(screen.queryByTestId('win-levers')).not.toBeInTheDocument()
    expect(screen.queryByTestId('win-drivers')).not.toBeInTheDocument()
  })

  describe('without the host’s reasons (an older host)', () => {
    const sentence = { ...tile, why: null, levers: [] }

    it('says in a sentence what the number rests on', () => {
      render(<WinTile tile={sentence} />)

      const drivers = screen.getByTestId('win-drivers')
      expect(drivers).toHaveTextContent(/Needs about 38 enemy health/)
      expect(drivers).toHaveTextContent(/the party deals about 11\.\d a round, so about 4 rounds/)
      expect(drivers).toHaveTextContent(
        /the party’s cards last about 5\.5 rounds \(Sawbones’s are the last to run out\)/
      )
      expect(screen.queryByTestId('win-why')).not.toBeInTheDocument()
    })

    it('says when the party cannot finish in time', () => {
      const late = { ...sentence, drivers: { ...tile.drivers!, roundsNeeded: null } }
      render(<WinTile tile={late} />)

      expect(screen.getByTestId('win-drivers')).toHaveTextContent(/cannot finish in time/)
    })

    it('says how many rounds are left to survive', () => {
      const survive = {
        ...sentence,
        drivers: { ...tile.drivers!, damageNeeded: null, roundsToSurvive: 8, roundsNeeded: null }
      }
      render(<WinTile tile={survive} />)

      expect(screen.getByTestId('win-drivers')).toHaveTextContent(
        /Needs the party to last 8 more rounds/
      )
    })

    it.each([
      ['health', /the party’s health lasts about 5\.5 rounds \(Sawbones is the last to fall\)/],
      ['characters', /enough characters fall in about 5\.5 rounds/],
      ['deadline', /a round limit ends it in 5\.5 rounds/]
    ])('names a %s limit', (limitKind, text) => {
      render(<WinTile tile={{ ...sentence, drivers: { ...tile.drivers!, limitKind } }} />)

      expect(screen.getByTestId('win-drivers')).toHaveTextContent(text)
    })

    it('says nothing limits the party when the race has no end in sight (the host’s 99 rounds)', () => {
      render(<WinTile tile={{ ...sentence, drivers: { ...tile.drivers!, roundsLeft: 99 } }} />)

      expect(screen.getByTestId('win-drivers')).toHaveTextContent(/nothing limits it/)
    })

    it('does not call a long but real limit no limit at all', () => {
      render(<WinTile tile={{ ...sentence, drivers: { ...tile.drivers!, roundsLeft: 92 } }} />)

      expect(screen.getByTestId('win-drivers')).not.toHaveTextContent(/nothing limits it/)
      expect(screen.getByTestId('win-drivers')).toHaveTextContent(/about 92 rounds/)
    })
  })

  it('names a reach objective for what it asks and shows how far along it is', () => {
    const reach = {
      type: 'ActorReachPosition',
      result: 'win',
      complete: false,
      optional: false,
      progress: 0.5,
      detail: '2 of 4 at the goal, about 3 rounds’ walk',
      modelled: true
    }
    render(<WinTile tile={{ ...tile, objectives: [reach] }} />)

    const row = screen.getByRole('row', { name: /Reach the goal/ })
    expect(within(row).getByText('2 of 4 at the goal, about 3 rounds’ walk')).toBeInTheDocument()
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
