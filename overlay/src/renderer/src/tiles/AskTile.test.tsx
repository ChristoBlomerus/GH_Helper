import { render, screen, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { IDLE_ASK, type AskView } from '../../../shared/ask'
import type { Advice, AdviceMessage, ScenarioInfo } from '../../../shared/protocol'
import { fixtureAdvice, fixtureState } from '../../../shared/protocolFixtures'
import { AskTile } from './AskTile'

function bodyOf(message: AdviceMessage): Advice {
  if (message.advice === null) throw new Error('the fixture has no advice')
  return message.advice
}

/** The fixture answer, with the advice changed. */
function answeredWith(change: Partial<Advice>): AskView {
  const message = fixtureAdvice()
  return { phase: 'answered', message: { ...message, advice: { ...bodyOf(message), ...change } } }
}

const answered: AskView = { phase: 'answered', message: fixtureAdvice() }
/** Where the game was when the fixture question was asked. */
const sameMoment: ScenarioInfo = {
  ...fixtureState().scenario,
  round: 3,
  phase: 'ActionSelection'
}
const laterMoment: ScenarioInfo = fixtureState().scenario

describe('before there is an answer', () => {
  test('asks the user to press the key, while idle', () => {
    render(<AskTile view={IDLE_ASK} scenario={null} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Press F10')
  })

  test('says it is working while the host works the question out', () => {
    render(<AskTile view={{ phase: 'asking', id: 4 }} scenario={null} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Working out')
  })

  test('says why there is no answer when the question failed, and how to try again', () => {
    render(
      <AskTile
        view={{ phase: 'failed', reason: 'The host stopped before it answered.' }}
        scenario={null}
      />
    )

    const tile = screen.getByTestId('tile-ask')
    expect(tile).toHaveTextContent('The host stopped before it answered.')
    expect(within(tile).getByText(/stopped before it answered/)).toHaveClass('t-note--warn')
  })

  test('shows the host’s own words when it could not answer', () => {
    render(
      <AskTile
        view={{ phase: 'answered', message: fixtureAdvice('advice-busy') }}
        scenario={null}
      />
    )

    expect(screen.getByTestId('tile-ask')).toHaveTextContent(
      'The last question is still being worked out.'
    )
  })
})

describe('an answer', () => {
  test('says when it was asked', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Round 3 · Action selection')
  })

  test('lists each character with the plays in the order the host ranked them, with their numbers and the reason', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    const berserker = screen.getAllByTestId('ask-character')[0]
    expect(within(berserker).getByRole('heading', { name: /Berserker/ })).toBeInTheDocument()
    const plays = within(berserker).getAllByTestId('ask-play')
    expect(plays).toHaveLength(2)
    expect(plays[0]).toHaveTextContent('Reckless Offensive top, then Blood Pact bottom')
    expect(plays[0]).toHaveTextContent('4.9 damage')
    expect(plays[0]).toHaveTextContent('0.6 kills')
    expect(plays[0]).toHaveTextContent('3 healed')
    expect(plays[0]).toHaveTextContent('1.3 taken')
    expect(plays[0]).toHaveTextContent('−1 stamina turn')
    expect(plays[0]).toHaveTextContent('Trades the most health')
    expect(plays[1]).toHaveTextContent('Blood Pact top, then Reckless Offensive bottom')
    expect(plays[1]).toHaveTextContent('0 stamina turns')
  })

  test('numbers the plays from one, and marks the best', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    const plays = screen.getAllByTestId('ask-play')
    expect(within(plays[0]).getByTestId('ask-rank')).toHaveTextContent('1')
    expect(within(plays[1]).getByTestId('ask-rank')).toHaveTextContent('2')
    expect(plays[0]).toHaveClass('ask-play--best')
    expect(plays[1]).not.toHaveClass('ask-play--best')
  })

  test('gives the steps of the best play only, in the tile', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.getByText(/Move 2, then Attack 4 on the Inox Guard/)).toBeInTheDocument()
    expect(screen.queryByText(/Attack 2 on the Inox Guard/)).not.toBeInTheDocument()
  })

  test('gives the steps of every play, in the full view', () => {
    render(<AskTile view={answered} scenario={sameMoment} full />)

    expect(screen.getByText(/Move 2, then Attack 4 on the Inox Guard/)).toBeInTheDocument()
    expect(screen.getByText(/Attack 2 on the Inox Guard/)).toBeInTheDocument()
  })

  test('says why a character has no plays instead of leaving a heading with nothing under it', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    const sawbones = screen.getAllByTestId('ask-character')[1]
    expect(within(sawbones).getByRole('heading', { name: /Sawbones/ })).toBeInTheDocument()
    expect(sawbones).toHaveTextContent('hand is not listed')
    expect(within(sawbones).queryAllByTestId('ask-play')).toHaveLength(0)
  })

  test('tells apart a choice of cards from the turn being played', () => {
    render(
      <AskTile
        view={answeredWith({
          characters: bodyOf(fixtureAdvice()).characters.map((character) => ({
            ...character,
            mode: 'selection'
          }))
        })}
        scenario={sameMoment}
      />
    )

    expect(screen.getAllByTestId('ask-character')[0]).toHaveTextContent('choosing cards')
  })

  test('gives only the best play of each character when several have plays, because the tile has room for one character’s three', () => {
    const [berserker] = bodyOf(fixtureAdvice()).characters
    const view = answeredWith({
      characters: [berserker, { ...berserker, classId: 'SawbonesID', name: 'Sawbones' }]
    })
    render(<AskTile view={view} scenario={sameMoment} />)

    const characters = screen.getAllByTestId('ask-character')
    expect(within(characters[0]).getAllByTestId('ask-play')).toHaveLength(1)
    expect(within(characters[1]).getAllByTestId('ask-play')).toHaveLength(1)
    expect(characters[0]).toHaveTextContent('Reckless Offensive top, then Blood Pact bottom')
    expect(characters[0]).not.toHaveTextContent('Blood Pact top, then Reckless Offensive bottom')
  })

  test('gives every play of every character in the full view', () => {
    const [berserker] = bodyOf(fixtureAdvice()).characters
    const view = answeredWith({
      characters: [berserker, { ...berserker, classId: 'SawbonesID', name: 'Sawbones' }]
    })
    render(<AskTile view={view} scenario={sameMoment} full />)

    for (const character of screen.getAllByTestId('ask-character')) {
      expect(within(character).getAllByTestId('ask-play')).toHaveLength(2)
    }
  })

  test('gives all of the plays of the one character who has any, even beside one with none', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.getAllByTestId('ask-play')).toHaveLength(2)
  })

  test('points to the full view when there are several characters, because the tile has room for one', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Shift+F9')
  })

  test('says what the plays do not cover: time that ran out and effects left out', () => {
    const message = fixtureAdvice()
    const [first, ...rest] = bodyOf(message).characters
    render(
      <AskTile
        view={answeredWith({
          characters: [{ ...first, complete: false, weighed: 9, possible: 24 }, ...rest]
        })}
        scenario={sameMoment}
      />
    )

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Out of time: 9 of 24 plays weighed')
    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Effects not counted: Wound.')
  })

  test('says so when nobody is acting and the host had no one to advise', () => {
    render(
      <AskTile
        view={answeredWith({
          characters: [],
          note: 'An Inox Guard is acting. There is nothing to advise.'
        })}
        scenario={sameMoment}
      />
    )

    expect(screen.getByTestId('tile-ask')).toHaveTextContent(
      'An Inox Guard is acting. There is nothing to advise.'
    )
  })

  test('says it has nothing to advise when there are no characters and no note either', () => {
    render(<AskTile view={answeredWith({ characters: [], note: null })} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Nothing to advise right now.')
  })

  test('says so when it is not known who is acting, so every character is shown', () => {
    render(<AskTile view={answeredWith({ provisional: true })} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('not known yet')
  })
})

describe('an answer that has gone stale', () => {
  test('says the game has moved on, and to ask again', () => {
    render(<AskTile view={answered} scenario={laterMoment} />)

    const tile = screen.getByTestId('tile-ask')
    expect(tile).toHaveTextContent('Asked in round 3; it is round 5 now.')
    expect(tile).toHaveTextContent('Press F10 to ask again.')
  })

  test('says nothing while the game is where it was', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).not.toHaveTextContent('Asked in round')
    expect(screen.getByTestId('tile-ask')).not.toHaveTextContent('ask again')
  })

  test('still shows the plays, because they may help the user work out the next ask', () => {
    render(<AskTile view={answered} scenario={laterMoment} />)

    expect(screen.getAllByTestId('ask-play')).toHaveLength(2)
  })
})
