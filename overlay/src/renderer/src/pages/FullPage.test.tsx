import { render, screen, within } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { IDLE_ASK } from '../../../shared/ask'
import { fixtureAdvice, fixtureState } from '../../../shared/protocolFixtures'
import { FullPage } from './FullPage'

const state = fixtureState()

describe('FullPage', () => {
  it('shows the Cards tile’s own full view, with every character’s cards', () => {
    render(<FullPage id="cards" state={state} status={null} quiet={false} ask={IDLE_ASK} />)

    const page = within(screen.getByRole('region', { name: 'Cards, full view' }))
    expect(page.getByRole('heading', { name: 'Berserker' })).toBeInTheDocument()
    expect(page.getByRole('row', { name: /Blood Pact/ })).toBeInTheDocument()
  })

  it('shows any other tile as it is, with the whole screen to grow into', () => {
    render(<FullPage id="damage" state={state} status={null} quiet={false} ask={IDLE_ASK} />)

    const page = within(screen.getByRole('region', { name: 'Damage, full view' }))
    expect(page.getByTestId('tile-damage')).toBeInTheDocument()
  })

  it('waits for the game before there is anything to show', () => {
    render(<FullPage id="cards" state={null} status={null} quiet={false} ask={IDLE_ASK} />)

    expect(screen.getByText('Waiting for the first snapshot from the game.')).toBeInTheDocument()
  })

  it('shows the answer to the ask with the steps of every play, not only the best', () => {
    render(
      <FullPage
        id="ask"
        state={state}
        status={null}
        quiet={false}
        ask={{ phase: 'answered', message: fixtureAdvice() }}
      />
    )

    const page = within(screen.getByRole('region', { name: 'What next?, full view' }))
    expect(page.getByText(/Move 2, then Attack 4 on the Inox Guard/)).toBeInTheDocument()
    expect(page.getByText(/Attack 2 on the Inox Guard/)).toBeInTheDocument()
  })

  it('shows the ask before the first snapshot, because the question does not need one', () => {
    render(<FullPage id="ask" state={null} status={null} quiet={false} ask={IDLE_ASK} />)

    const page = within(screen.getByRole('region', { name: 'What next?, full view' }))
    expect(page.getByTestId('tile-ask')).toHaveTextContent('Press F10')
  })
})
