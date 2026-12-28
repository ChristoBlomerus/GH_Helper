import { render, screen, within } from '@testing-library/react'
import { describe, expect, test } from 'vitest'
import { fixtureCatalogue, fixtureState } from '../../../shared/protocolFixtures'
import { CatalogueProvider } from './CatalogueProvider'
import { ReviewTile } from './ReviewTile'

const tile = fixtureState().tiles.review

function withCatalogue(ui: React.JSX.Element): void {
  render(<CatalogueProvider catalogue={fixtureCatalogue()}>{ui}</CatalogueProvider>)
}

describe('ReviewTile', () => {
  test('shows the latest round only: each moment with its character, its kind and its verdict', () => {
    render(<ReviewTile tile={tile} />)

    expect(screen.getByTestId('review-round')).toHaveTextContent('Round 5')
    const moments = screen.getAllByTestId('review-moment')
    expect(moments).toHaveLength(2)
    expect(moments[0]).toHaveTextContent('Berserker')
    expect(moments[0]).toHaveTextContent('turn')
    expect(within(moments[0]).getByTestId('review-verdict')).toHaveAttribute(
      'data-verdict',
      'advice'
    )
    expect(within(moments[0]).getByTestId('review-verdict')).toHaveTextContent('advice +1.3')
    expect(within(moments[0]).getByTestId('review-rank')).toHaveTextContent('played 3rd of 6')
    expect(moments[1]).toHaveTextContent('cards chosen')
  })

  test('sets the advice beside what was played, each with its title and score', () => {
    render(<ReviewTile tile={tile} />)

    const [turn] = screen.getAllByTestId('review-moment')
    expect(turn).toHaveTextContent('Advice')
    expect(turn).toHaveTextContent('Reckless Offensive top, then Blood Pact bottom')
    expect(turn).toHaveTextContent('score 4.9')
    expect(turn).toHaveTextContent('You played')
    expect(turn).toHaveTextContent('Blood Pact top, then Reckless Offensive bottom')
    expect(turn).toHaveTextContent('score 3.6')
  })

  test('says so when the advisor never ranked what was played, instead of a made-up score', () => {
    render(<ReviewTile tile={tile} />)

    const [, choice] = screen.getAllByTestId('review-moment')
    expect(within(choice).getByTestId('review-verdict')).toHaveTextContent('not weighed')
    expect(within(choice).getByTestId('review-unweighed')).toHaveTextContent(
      'Not one the advisor ranked'
    )
    expect(within(choice).queryByTestId('review-rank')).not.toBeInTheDocument()
  })

  test('says what the character did against what was expected, under a turn that has both', () => {
    render(<ReviewTile tile={tile} />)

    const [turn, choice] = screen.getAllByTestId('review-moment')
    expect(within(turn).getByTestId('review-figures')).toHaveTextContent(
      'Did: dealt 7 (expected 5.4) · kills 1 (1.2) · healed 0 (0) · party took 3 (2.1)'
    )
    // A moment with no turn behind it has nothing to say.
    expect(within(choice).queryByTestId('review-figures')).not.toBeInTheDocument()
  })

  test('adds your turns in the scenario to the foot, once there are figures for them', () => {
    const { rerender } = render(<ReviewTile tile={tile} />)
    expect(screen.getByTestId('review-turns')).toHaveTextContent(
      'Your turns: dealt 7 (expected 5.4) · kills 1 (1.2) · healed 0 (0) · party took 3 (2.1)'
    )

    rerender(
      <ReviewTile tile={{ ...tile, line: { ...tile.line!, predicted: null, actual: null } }} />
    )
    expect(screen.queryByTestId('review-turns')).not.toBeInTheDocument()
  })

  test('draws the cards of both sides from the catalogue', () => {
    withCatalogue(<ReviewTile tile={tile} />)

    const [turn] = screen.getAllByTestId('review-moment')
    const boxes = within(turn).getAllByTestId('ask-cards')
    expect(boxes).toHaveLength(2)
    for (const box of boxes) expect(within(box).getAllByTestId('card-face')).toHaveLength(2)
  })

  test('draws no cards before the catalogue has arrived, and the titles still say them', () => {
    render(<ReviewTile tile={tile} />)

    expect(screen.queryByTestId('ask-cards')).not.toBeInTheDocument()
    expect(screen.getAllByTestId('review-moment')[0]).toHaveTextContent('Blood Pact top')
  })

  test('shows the scenario in one line, and how many moments are still being judged', () => {
    render(<ReviewTile tile={tile} />)

    expect(screen.getByTestId('review-line')).toHaveTextContent(
      'As advised 1 of 3 · advice ahead by 1.3 in all · 1 not weighed'
    )
    expect(screen.getByText('Judging 1 more moment…')).toBeInTheDocument()
  })

  test('the full view lists every round, and a play that was the advice is shown once', () => {
    render(<ReviewTile tile={tile} full />)

    expect(screen.getByRole('region', { name: 'Round 5' })).toBeInTheDocument()
    const earlier = screen.getByRole('region', { name: 'Round 4' })
    const [asAdvised] = within(earlier).getAllByTestId('review-moment')
    expect(within(asAdvised).getByTestId('review-verdict')).toHaveTextContent('same')
    expect(asAdvised).toHaveTextContent('Advice, as played')
    expect(asAdvised).not.toHaveTextContent('You played')
    expect(screen.queryByTestId('review-round')).not.toBeInTheDocument()
  })

  test('says what to expect while nothing has been judged, and how many are coming', () => {
    const { rerender } = render(
      <ReviewTile tile={{ availability: 'ok', rows: [], line: null, pending: 0 }} />
    )
    expect(screen.getByTestId('tile-review')).toHaveTextContent('Nothing to review yet')

    rerender(<ReviewTile tile={{ availability: 'ok', rows: [], line: null, pending: 4 }} />)
    expect(screen.getByTestId('tile-review')).toHaveTextContent('Judging 4 more moments…')
  })

  test.each([
    ['loading', 'Loading the rules…'],
    ['missing', 'The rules export was not found'],
    ['failed', 'The rules export could not be read.']
  ])('says why there is no review while the rules are %s', (availability, text) => {
    render(<ReviewTile tile={{ availability, rows: [], line: null, pending: 0 }} />)

    expect(screen.getByTestId('tile-review')).toHaveTextContent(text)
  })
})
