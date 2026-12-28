import { act, fireEvent, render, screen, within } from '@testing-library/react'
import { StrictMode } from 'react'
import { afterEach, beforeEach, expect, test } from 'vitest'
import { fixtureAdvice, fixtureState } from '../../shared/protocolFixtures'
import { TILE_IDS } from '../../shared/layout'
import App from './App'
import { defaultLayout, hideTile } from './layout/layout'
import {
  TEST_DISPLAY,
  installFakeBridge,
  removeFakeBridge,
  type FakeBridge
} from './test/fakeBridge'

let bridge: FakeBridge

beforeEach(() => {
  bridge = installFakeBridge()
})

afterEach(removeFakeBridge)

/** Lets the first answers from the bridge (the display and the saved layouts) arrive. */
async function mount(ui: React.JSX.Element = <App />): Promise<ReturnType<typeof render>> {
  const view = render(ui)
  await act(async () => {
    await Promise.resolve()
    await Promise.resolve()
  })
  return view
}

test('shows every tile at its default place, with no edit bar or toolbar, in view mode', async () => {
  await mount()

  // Every tile but the review, the goal, the key moments, the records and the team tile, which start hidden because a tenth tile does not fit a 1080p screen (docs/phase-4-plan.md §4f).
  const startsHidden = ['review', 'goal', 'moments', 'records', 'team']
  for (const id of TILE_IDS.filter((tile) => !startsHidden.includes(tile))) {
    expect(screen.getByTestId(`frame-${id}`)).toBeInTheDocument()
  }
  expect(screen.queryByTestId('frame-review')).not.toBeInTheDocument()
  expect(screen.queryByTestId('frame-goal')).not.toBeInTheDocument()
  expect(screen.queryByTestId('frame-moments')).not.toBeInTheDocument()
  expect(screen.queryByTestId('frame-records')).not.toBeInTheDocument()
  expect(screen.queryByTestId('frame-team')).not.toBeInTheDocument()
  expect(screen.queryByRole('complementary', { name: 'Edit layout' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button')).not.toBeInTheDocument()
})

test('the review tile starts hidden, and the edit bar offers it', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Show Review' }))

  expect(screen.getByTestId('frame-review')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'goal',
    'moments',
    'records',
    'team'
  ])
})

test('the goal tile starts hidden too, and shows its figures once it is shown', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Show Goal' }))

  expect(screen.getByTestId('frame-goal')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'moments',
    'records',
    'team'
  ])
})

test('the key moments tile starts hidden too, and is offered by the edit bar', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Show Key moments' }))

  expect(screen.getByTestId('frame-moments')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'goal',
    'records',
    'team'
  ])
})

test('the team tile starts hidden too, and is offered by the edit bar', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Show Team synergy' }))

  expect(screen.getByTestId('frame-team')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'goal',
    'moments',
    'records'
  ])
})

test('the records tile starts hidden too, and is offered by the edit bar', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Show Records' }))

  expect(screen.getByTestId('frame-records')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'goal',
    'moments',
    'team'
  ])
})

test('shows the edit bar and the tiles’ handles while editing, and takes them away again after', async () => {
  await mount()

  act(() => bridge.pushMode('edit'))
  expect(screen.getByText(/drag a tile by its title bar/)).toBeInTheDocument()
  expect(screen.getByTestId('frame-damage-handle')).toBeInTheDocument()

  act(() => bridge.pushMode('view'))
  expect(screen.queryByText(/drag a tile by its title bar/)).not.toBeInTheDocument()
  expect(screen.queryByTestId('frame-damage-handle')).not.toBeInTheDocument()
})

test('Shift+F9 opens the toolbar on Home, and playing has no toolbar', async () => {
  await mount()
  expect(screen.queryByRole('navigation', { name: 'Overlay pages' })).not.toBeInTheDocument()

  act(() => bridge.pushMode('edit'))

  expect(screen.getByRole('navigation', { name: 'Overlay pages' })).toBeInTheDocument()
  expect(screen.getByRole('button', { name: 'Home' })).toHaveAttribute('aria-current', 'page')
  expect(screen.getByTestId('frame-board')).toBeInTheDocument()
})

test('a tile in the toolbar shows its full view in place of Home, and Home brings the tiles back', async () => {
  await mount()
  act(() => {
    bridge.pushState(fixtureState())
    bridge.pushMode('edit')
  })

  fireEvent.click(screen.getByRole('button', { name: 'Cards' }))

  expect(screen.getByRole('region', { name: 'Cards, full view' })).toBeInTheDocument()
  expect(screen.getByRole('heading', { name: 'Berserker' })).toBeInTheDocument()
  expect(screen.queryByTestId('frame-board')).not.toBeInTheDocument()
  expect(screen.queryByRole('complementary', { name: 'Edit layout' })).not.toBeInTheDocument()

  fireEvent.click(screen.getByRole('button', { name: 'Home' }))

  expect(screen.queryByRole('region', { name: 'Cards, full view' })).not.toBeInTheDocument()
  expect(screen.getByTestId('frame-board')).toBeInTheDocument()
  expect(screen.getByRole('complementary', { name: 'Edit layout' })).toBeInTheDocument()
})

test('a full view stays up in the game and on the next Shift+F9, until Home is picked', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Damage' }))

  act(() => bridge.pushMode('view'))

  expect(screen.getByRole('region', { name: 'Damage, full view' })).toBeInTheDocument()
  expect(screen.queryByTestId('frame-damage')).not.toBeInTheDocument()
  expect(screen.queryByRole('navigation', { name: 'Overlay pages' })).not.toBeInTheDocument()
  expect(screen.queryByRole('button')).not.toBeInTheDocument()

  act(() => bridge.pushMode('edit'))

  expect(screen.getByRole('button', { name: 'Damage' })).toHaveAttribute('aria-current', 'page')

  fireEvent.click(screen.getByRole('button', { name: 'Home' }))
  act(() => bridge.pushMode('view'))

  expect(screen.queryByRole('region', { name: 'Damage, full view' })).not.toBeInTheDocument()
  expect(screen.getByTestId('frame-damage')).toBeInTheDocument()
})

/** The app in the game with a tile's full view up, picked through the toolbar. */
async function playWithFullView(entry: string): Promise<void> {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: entry }))
  act(() => bridge.pushMode('view'))
}

const fullView = (title: string): HTMLElement | null =>
  screen.queryByRole('region', { name: `${title}, full view` })

test('asking while another full view is up turns to the What next? view, which stays', async () => {
  await playWithFullView('Cards')
  const message = fixtureAdvice()

  act(() => bridge.pushAsk({ phase: 'asking', id: message.id }))
  expect(fullView('What next?')).toHaveTextContent('Working out')
  act(() => bridge.pushAsk({ phase: 'answered', message }))

  expect(fullView('What next?')).toHaveTextContent('Reckless Offensive top, then Blood Pact bottom')
  expect(fullView('Cards')).not.toBeInTheDocument()
  act(() => bridge.pushMode('edit'))
  expect(screen.getByRole('button', { name: 'What next?' })).toHaveAttribute('aria-current', 'page')
})

test('asking with no host to ask turns to the What next? view too, to say why', async () => {
  await playWithFullView('Cards')

  act(() => bridge.pushAsk({ phase: 'failed', reason: 'The host is not running.' }))

  expect(fullView('What next?')).toHaveTextContent('The host is not running.')
})

test('asking on Home stays on Home, where the tile has the answer', async () => {
  await mount()

  act(() => bridge.pushAsk({ phase: 'asking', id: 1 }))

  expect(fullView('What next?')).not.toBeInTheDocument()
  expect(screen.getByTestId('tile-ask')).toHaveTextContent('Working out')
})

test.each([
  ['the answer', { phase: 'answered', message: fixtureAdvice() } as const],
  ['the news that no answer came', { phase: 'failed', reason: 'No answer in time.' } as const]
])('%s to an earlier question leaves the view picked since then', async (_, outcome) => {
  await mount()
  act(() => bridge.pushAsk({ phase: 'asking', id: fixtureAdvice().id }))
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Damage' }))

  act(() => bridge.pushAsk(outcome))

  expect(fullView('Damage')).toBeInTheDocument()
})

test('a toolbar click still works when Windows threw its button-down away', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  // What reaches the page when Windows drops the button-down: only the button-up.
  const cards = screen.getByRole('button', { name: 'Cards' })
  await act(async () => {
    cards.dispatchEvent(
      new PointerEvent('pointerup', { bubbles: true, pointerType: 'mouse', button: 0, buttons: 0 })
    )
    await new Promise((resolve) => setTimeout(resolve, 0))
  })

  expect(screen.getByRole('region', { name: 'Cards, full view' })).toBeInTheDocument()
})

test('a tile removed from Home keeps its toolbar entry and its full view', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Hide Cards' }))

  expect(screen.queryByTestId('frame-cards')).not.toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: 'Cards' }))

  expect(screen.getByRole('region', { name: 'Cards, full view' })).toBeInTheDocument()
})

test('hiding a tile saves the layout, and the edit bar offers the tile back', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))

  fireEvent.click(screen.getByRole('button', { name: 'Hide Damage' }))

  expect(screen.queryByTestId('frame-damage')).not.toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'goal',
    'moments',
    'records',
    'team',
    'damage'
  ])

  fireEvent.click(screen.getByRole('button', { name: 'Show Damage' }))

  expect(screen.getByTestId('frame-damage')).toBeInTheDocument()
  expect(bridge.saved.at(-1)?.displays[TEST_DISPLAY.key].hidden).toEqual([
    'review',
    'goal',
    'moments',
    'records',
    'team'
  ])
})

test('starts with the tiles that were hidden last time still hidden', async () => {
  removeFakeBridge()
  bridge = installFakeBridge({
    layout: {
      v: 1,
      displays: { [TEST_DISPLAY.key]: hideTile(defaultLayout(TEST_DISPLAY), 'deck') }
    }
  })

  await mount()

  expect(screen.queryByTestId('frame-deck')).not.toBeInTheDocument()
  expect(screen.getByTestId('frame-board')).toBeInTheDocument()
})

/** A layout with every tile removed from Home (docs/phase-4-play-plan.md §4m M1). */
const EMPTY_HOME = TILE_IDS.reduce(hideTile, defaultLayout(TEST_DISPLAY))

async function mountWithEmptyHome(): Promise<void> {
  removeFakeBridge()
  bridge = installFakeBridge({ layout: { v: 1, displays: { [TEST_DISPLAY.key]: EMPTY_HOME } } })
  await mount()
}

test('says Home is empty, in the game, when every tile has been removed from it', async () => {
  await mountWithEmptyHome()

  expect(screen.getByRole('status')).toHaveTextContent('No tiles on Home. Shift+F9 to add tiles.')
})

test('does not say Home is empty while editing, because the edit bar lists the hidden tiles then', async () => {
  await mountWithEmptyHome()

  act(() => bridge.pushMode('edit'))

  expect(screen.queryByText(/No tiles on Home/)).not.toBeInTheDocument()
  expect(screen.getByRole('complementary', { name: 'Edit layout' })).toBeInTheDocument()
})

test('does not say Home is empty while one tile is on it', async () => {
  const onlyBoard = TILE_IDS.filter((id) => id !== 'board').reduce(
    hideTile,
    defaultLayout(TEST_DISPLAY)
  )
  removeFakeBridge()
  bridge = installFakeBridge({ layout: { v: 1, displays: { [TEST_DISPLAY.key]: onlyBoard } } })

  await mount()

  expect(screen.getByTestId('frame-board')).toBeInTheDocument()
  expect(screen.queryByText(/No tiles on Home/)).not.toBeInTheDocument()
})

test('does not say Home is empty with the default tiles', async () => {
  await mount()

  expect(screen.queryByText(/No tiles on Home/)).not.toBeInTheDocument()
})

test('does not say Home is empty on a tile’s full view in the game', async () => {
  await mountWithEmptyHome()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Damage' }))

  act(() => bridge.pushMode('view'))

  expect(screen.getByRole('region', { name: 'Damage, full view' })).toBeInTheDocument()
  expect(screen.queryByText(/No tiles on Home/)).not.toBeInTheDocument()
})

test('reset puts the hidden tiles back and offers an undo', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Hide Deck' }))

  fireEvent.click(screen.getByRole('button', { name: 'Reset layout' }))

  expect(screen.getByTestId('frame-deck')).toBeInTheDocument()
  fireEvent.click(screen.getByRole('button', { name: /Undo reset/ }))
  expect(screen.queryByTestId('frame-deck')).not.toBeInTheDocument()
})

test('the tray’s reset command switches the tiles back to the default layout', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Hide Pace' }))

  act(() => bridge.pushCommand('reset-layout'))

  expect(screen.getByTestId('frame-pace')).toBeInTheDocument()
})

test('the tray’s reset leaves a full view for Home, where the reset can be undone', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  fireEvent.click(screen.getByRole('button', { name: 'Hide Pace' }))
  fireEvent.click(screen.getByRole('button', { name: 'Cards' }))
  act(() => bridge.pushMode('view'))

  // What the tray's Reset layout does: it opens edit mode, then sends the command.
  act(() => bridge.pushMode('edit'))
  act(() => bridge.pushCommand('reset-layout'))

  expect(screen.queryByRole('region', { name: 'Cards, full view' })).not.toBeInTheDocument()
  expect(screen.getByTestId('frame-pace')).toBeInTheDocument()
  expect(screen.getByRole('button', { name: /Undo reset/ })).toBeInTheDocument()
})

test('listens on each channel exactly once, also under StrictMode, and stops when it unmounts', async () => {
  const { unmount } = await mount(
    <StrictMode>
      <App />
    </StrictMode>
  )

  const channels = ['mode', 'state', 'status', 'display', 'command', 'ask', 'cardSharing'] as const
  for (const channel of channels) {
    expect(bridge.listenerCount(channel)).toBe(1)
  }

  unmount()

  for (const channel of channels) {
    expect(bridge.listenerCount(channel)).toBe(0)
  }
})

test('the toolbar shows the tray’s cards shared choice once main has said, and a click asks for another', async () => {
  await mount()
  act(() => bridge.pushMode('edit'))
  expect(screen.queryByRole('group', { name: 'Cards shared' })).not.toBeInTheDocument()

  act(() => bridge.pushCardSharing({ mode: 'yours', canChoose: true }))
  const group = within(screen.getByRole('group', { name: 'Cards shared' }))
  expect(group.getByRole('button', { name: 'Yours' })).toHaveAttribute('aria-pressed', 'true')

  fireEvent.click(group.getByRole('button', { name: 'Everyone’s' }))
  expect(bridge.sharingChoices).toEqual(['all'])
  // The button follows main, not the click: it moves once the tray says the choice was made.
  expect(group.getByRole('button', { name: 'Yours' })).toHaveAttribute('aria-pressed', 'true')
  act(() => bridge.pushCardSharing({ mode: 'all', canChoose: true }))
  expect(group.getByRole('button', { name: 'Everyone’s' })).toHaveAttribute('aria-pressed', 'true')
})

test('the toolbar shows the choice main held before the page was listening', async () => {
  removeFakeBridge()
  bridge = installFakeBridge({ cardSharing: { mode: 'none', canChoose: true } })
  await mount()
  act(() => bridge.pushMode('edit'))

  expect(screen.getByRole('button', { name: 'Nobody’s' })).toHaveAttribute('aria-pressed', 'true')
})

test('shows where the question has got to, in the What next? tile, from asking to the answer', async () => {
  await mount()
  expect(screen.getByTestId('tile-ask')).toHaveTextContent('Press F10')

  act(() => bridge.pushAsk({ phase: 'asking', id: 1 }))
  expect(screen.getByTestId('tile-ask')).toHaveTextContent('Working out')

  act(() => bridge.pushAsk({ phase: 'answered', message: fixtureAdvice() }))
  expect(screen.getByTestId('tile-ask')).toHaveTextContent(
    'Reckless Offensive top, then Blood Pact bottom'
  )
})

test('keeps the answer while the toolbar shows a full view, and gives it back on Home', async () => {
  await mount()
  act(() => {
    bridge.pushAsk({ phase: 'answered', message: fixtureAdvice() })
    bridge.pushMode('edit')
  })

  fireEvent.click(screen.getByRole('button', { name: 'What next?' }))

  const page = within(screen.getByRole('region', { name: 'What next?, full view' }))
  expect(page.getByText(/Attack 2 on the Inox Guard/)).toBeInTheDocument()

  fireEvent.click(screen.getByRole('button', { name: 'Home' }))

  expect(screen.getByTestId('tile-ask')).toHaveTextContent(
    'Reckless Offensive top, then Blood Pact bottom'
  )
})

test('says an answer is old once the game has moved on from the round it was asked in', async () => {
  await mount()

  act(() => {
    bridge.pushState(fixtureState())
    bridge.pushAsk({ phase: 'answered', message: fixtureAdvice() })
  })

  expect(screen.getByTestId('tile-ask')).toHaveTextContent('Asked in round 3; it is round 5 now.')
})

test('renders without a preload bridge, waiting for the host', async () => {
  removeFakeBridge()

  await mount()

  expect(screen.getByTestId('host-state')).toHaveTextContent('Waiting for the host…')
  expect(screen.getByTestId('frame-board')).toBeInTheDocument()
})

test('shows what the host pushes: its status and the scenario round', async () => {
  await mount()
  expect(screen.getByTestId('host-state')).toHaveTextContent('Waiting for the host…')

  const state = fixtureState()
  act(() => {
    bridge.pushStatus({ run: { state: 'running' }, hostMode: 'replay', status: null })
    bridge.pushState(state)
  })

  expect(screen.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  expect(screen.getByTestId('scenario-round')).toHaveTextContent(`Round ${state.scenario.round}`)
  expect(screen.getByTestId('tile-damage')).not.toHaveTextContent('No data yet')
})
