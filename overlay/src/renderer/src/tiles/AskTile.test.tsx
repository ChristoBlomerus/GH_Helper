import { render, screen, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { IDLE_ASK, type AskView } from '../../../shared/ask'
import type { Advice, AdviceMessage, Plan, ScenarioInfo } from '../../../shared/protocol'
import {
  fixtureAdvice,
  fixtureCatalogue,
  fixturePlan,
  fixtureState
} from '../../../shared/protocolFixtures'
import { AskTile } from './AskTile'
import { CatalogueProvider } from './CatalogueProvider'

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

describe('the party plan', () => {
  /** The golden answer saying a plan follows; `plan` is what came after it, or null for none, and absent while it is awaited. */
  function planned(plan?: Plan | null): AskView {
    const message = fixtureAdvice()
    const view = {
      phase: 'answered' as const,
      message: { ...message, advice: { ...bodyOf(message), planFollows: true } }
    }
    return plan === undefined ? view : { ...view, plan }
  }

  function goldenPlan(): Plan {
    const plan = fixturePlan().plan
    if (plan === null) throw new Error('the fixture has no plan')
    return plan
  }

  /** The golden plan with nothing in it changed. */
  const unchanged: Plan = {
    ...goldenPlan(),
    summary: 'Each character’s own best is also the best together.',
    characters: goldenPlan().characters.map((seat) => ({ ...seat, changed: false }))
  }

  test('says one is being worked out, with the answer already on show', () => {
    render(<AskTile view={planned()} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('Working out the party plan')
    expect(screen.getAllByTestId('ask-play')).toHaveLength(2)
  })

  test('takes the place of the separate advice when it changes it, a line for each character', () => {
    render(<AskTile view={planned(goldenPlan())} scenario={sameMoment} />)

    const seats = screen.getAllByTestId('ask-party-seat')
    expect(seats).toHaveLength(2)
    expect(seats[0]).toHaveTextContent('Plagueherald')
    expect(seats[0]).not.toHaveTextContent('changed')
    expect(seats[1]).toHaveTextContent('Soothsinger')
    expect(seats[1]).toHaveTextContent('changed')
    expect(screen.getByTestId('ask-party')).toHaveTextContent('worth 3.4 more')
    expect(screen.queryByTestId('ask-character')).not.toBeInTheDocument()
    expect(screen.getByTestId('tile-ask')).not.toHaveTextContent('Working out')
  })

  test("marks another player's character as an ally, and says when it has chosen its cards", () => {
    render(<AskTile view={planned(goldenPlan())} scenario={sameMoment} />)

    const [plagueherald, soothsinger] = screen.getAllByTestId('ask-party-seat')
    expect(plagueherald).toHaveTextContent('ally, chosen')
    expect(soothsinger).not.toHaveTextContent('ally')
  })

  test('marks an ally that has not chosen yet as an ally only, a suggestion', () => {
    const plan = goldenPlan()
    const suggested: Plan = {
      ...plan,
      characters: plan.characters.map((seat, index) =>
        index === 0 ? { ...seat, fixed: false } : seat
      )
    }
    render(<AskTile view={planned(suggested)} scenario={sameMoment} />)

    const [plagueherald] = screen.getAllByTestId('ask-party-seat')
    expect(plagueherald).toHaveTextContent('ally')
    expect(plagueherald).not.toHaveTextContent('chosen')
  })

  test('says all hands are shared under a plan that has an ally in it, and only then', () => {
    const { rerender } = render(
      <AskTile view={planned(goldenPlan())} scenario={{ ...sameMoment, sharing: 'all' }} />
    )
    expect(screen.getByTestId('ask-party')).toContainElement(screen.getByTestId('sharing-note'))
    expect(screen.getByTestId('sharing-note')).toHaveTextContent('All hands shared')

    rerender(
      <AskTile view={planned(goldenPlan())} scenario={{ ...sameMoment, sharing: 'yours' }} />
    )
    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()

    const noAlly: Plan = {
      ...goldenPlan(),
      characters: goldenPlan().characters.map((seat) => ({ ...seat, ally: false }))
    }
    rerender(<AskTile view={planned(noAlly)} scenario={{ ...sameMoment, sharing: 'all' }} />)
    expect(screen.queryByTestId('sharing-note')).not.toBeInTheDocument()
  })

  test('has every step and keeps the separate advice under it in the full view', () => {
    render(<AskTile view={planned(goldenPlan())} scenario={sameMoment} full />)

    expect(screen.getByTestId('ask-party')).toHaveTextContent('Echoing Aria top: Shield 2')
    expect(screen.getAllByTestId('ask-character')).toHaveLength(2)
  })

  test('that changes nothing only adds its sentence to the advice', () => {
    render(<AskTile view={planned(unchanged)} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).toHaveTextContent('also the best together')
    expect(screen.queryByTestId('ask-party')).not.toBeInTheDocument()
    expect(screen.getAllByTestId('ask-play')).toHaveLength(2)
  })

  test('that did not come leaves the answer as it was', () => {
    render(<AskTile view={planned(null)} scenario={sameMoment} />)

    expect(screen.getByTestId('tile-ask')).not.toHaveTextContent('party plan')
    expect(screen.getAllByTestId('ask-play')).toHaveLength(2)
  })
})

describe('the cards of a play', () => {
  /** The tile with the host's catalogue, as the app gives it. */
  function withCards(view: AskView, full = false): ReturnType<typeof render> {
    return render(
      <CatalogueProvider catalogue={fixtureCatalogue()}>
        <AskTile view={view} scenario={sameMoment} full={full} />
      </CatalogueProvider>
    )
  }

  function faceNamed(play: HTMLElement, name: string): HTMLElement {
    return within(play).getByRole('article', { name: new RegExp(`^${name},`) })
  }

  function halfOf(face: HTMLElement, slot: 'top' | 'bottom'): HTMLElement {
    const half = within(face)
      .getAllByTestId('card-half')
      .find((element) => element.dataset.half === slot)
    if (half === undefined) throw new Error(`no ${slot} half`)
    return half
  }

  test('draws each play’s two cards from the catalogue, the half to play outlined with its order', () => {
    withCards(answered)

    const [best] = screen.getAllByTestId('ask-play')
    expect(within(best).getAllByTestId('card-face')).toHaveLength(2)
    const reckless = faceNamed(best, 'Reckless Offensive')
    const pact = faceNamed(best, 'Blood Pact')
    expect(halfOf(reckless, 'top')).toHaveClass('card-half--played')
    expect(within(halfOf(reckless, 'top')).getByTestId('card-order')).toHaveTextContent('1')
    expect(halfOf(pact, 'bottom')).toHaveClass('card-half--played')
    expect(within(halfOf(pact, 'bottom')).getByTestId('card-order')).toHaveTextContent('2')
    expect(halfOf(pact, 'bottom')).toHaveTextContent('lost')
  })

  test('marks a default action and the item that lets a half be played', () => {
    withCards(answered)

    const second = screen.getAllByTestId('ask-play')[1]
    expect(halfOf(faceNamed(second, 'Blood Pact'), 'top')).toHaveTextContent('default')
    expect(halfOf(faceNamed(second, 'Reckless Offensive'), 'bottom')).toHaveTextContent(
      'via Ring of Haste'
    )
  })

  test('circles the initiative of the card the play leads with', () => {
    withCards(answered)

    const [best] = screen.getAllByTestId('ask-play')
    const initiative = (name: string): HTMLElement =>
      within(faceNamed(best, name)).getByTestId('card-initiative')
    expect(initiative('Blood Pact')).toHaveClass('card-face__init--lead')
    expect(initiative('Reckless Offensive')).not.toHaveClass('card-face__init--lead')
  })

  test('folds the half not played to one line on the tile, and shows both halves in full in the full view', () => {
    const { unmount } = withCards(answered)
    const [best] = screen.getAllByTestId('ask-play')
    expect(halfOf(faceNamed(best, 'Reckless Offensive'), 'bottom')).toHaveClass('card-half--fold')
    unmount()

    withCards(answered, true)
    const [fullBest] = screen.getAllByTestId('ask-play')
    const bottom = halfOf(faceNamed(fullBest, 'Reckless Offensive'), 'bottom')
    expect(bottom).toHaveClass('card-half--dim')
    expect(bottom).not.toHaveClass('card-half--fold')
  })

  test('gives each character the cards of the one play the tile has room for', () => {
    const [berserker] = bodyOf(fixtureAdvice()).characters
    withCards(
      answeredWith({
        characters: [berserker, { ...berserker, classId: 'SawbonesID', name: 'Sawbones' }]
      })
    )

    const boxes = screen.getAllByTestId('ask-cards')
    expect(boxes).toHaveLength(2)
    for (const box of boxes) expect(within(box).getAllByTestId('card-face')).toHaveLength(2)
  })

  test('draws no cards before the catalogue has arrived, and the title and steps still name them', () => {
    render(<AskTile view={answered} scenario={sameMoment} />)

    expect(screen.queryByTestId('ask-cards')).not.toBeInTheDocument()
    expect(screen.getAllByTestId('ask-play')[0]).toHaveTextContent(
      'Reckless Offensive top, then Blood Pact bottom'
    )
  })

  test('leaves out a card the catalogue does not have and draws the rest', () => {
    const [berserker] = bodyOf(fixtureAdvice()).characters
    const [best, ...rest] = berserker.plays
    const view = answeredWith({
      characters: [
        {
          ...berserker,
          plays: [
            { ...best, cards: [...best.cards, { ...best.cards[0], cardId: 9999, order: 3 }] },
            ...rest
          ]
        }
      ]
    })
    withCards(view)

    expect(within(screen.getAllByTestId('ask-play')[0]).getAllByTestId('card-face')).toHaveLength(2)
  })

  test('draws the cards of each seat in the party plan, and none for a long rest', () => {
    const plan = fixturePlan().plan
    if (plan === null) throw new Error('the fixture has no plan')
    const message = fixtureAdvice()
    const view: AskView = {
      phase: 'answered',
      message: { ...message, advice: { ...bodyOf(message), planFollows: true } },
      plan
    }
    withCards(view)

    const [plagueherald, soothsinger] = screen.getAllByTestId('ask-party-seat')
    expect(within(plagueherald).getAllByTestId('card-face')).toHaveLength(2)
    expect(within(soothsinger).queryByTestId('card-face')).not.toBeInTheDocument()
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
