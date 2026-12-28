import type { ElectronApplication, Locator, Page } from '@playwright/test'
import type { DisplayLayout, TileId } from '../src/shared/layout'
import {
  expect,
  readLayoutFile,
  resetLayoutFromTray,
  setDisplayKey,
  setMode,
  test
} from './fixtures'

/** How long the page and main take to get a change into layout.json (main waits 0.5 s after the last change). */
const SAVE_TIMEOUT_MS = 5000

type Corner = { x: number; y: number }

async function cornerOf(tile: Locator): Promise<Corner> {
  const box = await tile.boundingBox()
  if (box === null) throw new Error('the tile has no box on the page')
  return { x: Math.round(box.x), y: Math.round(box.y) }
}

/** Drags a tile by its title bar, with the mouse the way a person would. */
async function dragTile(page: Page, id: TileId, by: Corner): Promise<void> {
  const handle = await page.getByTestId(`frame-${id}-handle`).boundingBox()
  if (handle === null) throw new Error(`${id} has no title bar to drag by`)
  const start = { x: handle.x + 40, y: handle.y + handle.height / 2 }
  await page.mouse.move(start.x, start.y)
  await page.mouse.down()
  await page.mouse.move(start.x + by.x / 2, start.y + by.y / 2, { steps: 5 })
  await page.mouse.move(start.x + by.x, start.y + by.y, { steps: 5 })
  await page.mouse.up()
}

/** The layout of the one display these tests run on, once a change has been saved. */
async function savedDisplayLayout(userData: string): Promise<DisplayLayout> {
  let found: DisplayLayout | undefined
  await expect
    .poll(
      () => {
        const file = readLayoutFile(userData)
        found = file === null ? undefined : Object.values(file.displays)[0]
        return found !== undefined
      },
      { timeout: SAVE_TIMEOUT_MS }
    )
    .toBe(true)
  return found as DisplayLayout
}

async function startEditing(
  launch: () => Promise<ElectronApplication>
): Promise<{ app: ElectronApplication; page: Page }> {
  const app = await launch()
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-damage')).toBeVisible()
  await setMode(app, 'edit')
  await expect(page.getByTestId('frame-damage-handle')).toBeVisible()
  return { app, page }
}

test('a tile moved in edit mode is saved, and is in the same place after a restart', async ({
  launch,
  userData
}) => {
  const first = await startEditing(launch)
  const before = await cornerOf(first.page.getByTestId('frame-damage'))

  await dragTile(first.page, 'damage', { x: -240, y: 96 })

  const moved = await cornerOf(first.page.getByTestId('frame-damage'))
  expect(moved).toEqual({ x: before.x - 240, y: before.y + 96 })
  await expect
    .poll(
      async () =>
        (await savedDisplayLayout(userData)).tiles.find((tile) => tile.id === 'damage') ?? null,
      { timeout: SAVE_TIMEOUT_MS }
    )
    .toMatchObject(moved)
  await first.app.close()

  const second = await launch()
  const page = await second.firstWindow()
  await expect(page.getByTestId('frame-damage')).toBeVisible()
  expect(await cornerOf(page.getByTestId('frame-damage'))).toEqual(moved)
})

test('a hidden tile stays hidden after a restart, and the edit bar brings it back', async ({
  launch,
  userData
}) => {
  const first = await startEditing(launch)

  await first.page.getByRole('button', { name: 'Hide Deck' }).click()

  await expect(first.page.getByTestId('frame-deck')).toHaveCount(0)
  await expect
    .poll(async () => (await savedDisplayLayout(userData)).hidden, { timeout: SAVE_TIMEOUT_MS })
    .toEqual(['review', 'goal', 'moments', 'records', 'team', 'deck']) // the review, the goal, the key moments, the records and the team tile start hidden (docs/phase-4-plan.md §4f)
  await first.app.close()

  const second = await launch()
  const page = await second.firstWindow()
  await expect(page.getByTestId('frame-damage')).toBeVisible()
  await expect(page.getByTestId('frame-deck')).toHaveCount(0)

  await setMode(second, 'edit')
  await page.getByRole('button', { name: 'Show Deck' }).click()

  await expect(page.getByTestId('frame-deck')).toBeVisible()
})

test('with every tile hidden, the game view says that Home is empty (F9 shows an overlay with nothing on it)', async ({
  launch
}) => {
  const { app, page } = await startEditing(launch)
  const hide = page.getByRole('button', { name: /^Hide / })
  while ((await hide.count()) > 0) await hide.first().click()
  await expect(page.locator('[data-testid^="frame-"][data-testid$="-handle"]')).toHaveCount(0)

  await setMode(app, 'view')

  await expect(page.getByText('No tiles on Home. Shift+F9 to add tiles.')).toBeVisible()
  await setMode(app, 'edit')
  await expect(page.getByText('No tiles on Home. Shift+F9 to add tiles.')).toHaveCount(0)
})

test('reset puts the tiles back where they started, and undo brings the moved layout back', async ({
  launch
}) => {
  const { page } = await startEditing(launch)
  const start = await cornerOf(page.getByTestId('frame-damage'))
  await dragTile(page, 'damage', { x: -240, y: 96 })
  const moved = await cornerOf(page.getByTestId('frame-damage'))
  expect(moved).not.toEqual(start)

  await page.getByRole('button', { name: 'Reset layout' }).click()

  await expect.poll(() => cornerOf(page.getByTestId('frame-damage'))).toEqual(start)
  await page.getByRole('button', { name: /Undo reset/ }).click()
  await expect.poll(() => cornerOf(page.getByTestId('frame-damage'))).toEqual(moved)
  await expect(page.getByRole('button', { name: /Undo reset/ })).toHaveCount(0)
})

test('the tray’s reset opens edit mode and puts the default layout back', async ({ launch }) => {
  const { app, page } = await startEditing(launch)
  const start = await cornerOf(page.getByTestId('frame-damage'))
  await dragTile(page, 'damage', { x: -240, y: 96 })
  await setMode(app, 'view')
  await expect(page.getByTestId('frame-damage-handle')).toHaveCount(0)

  await resetLayoutFromTray(app)

  await expect(page.getByTestId('frame-damage-handle')).toBeVisible()
  await expect.poll(() => cornerOf(page.getByTestId('frame-damage'))).toEqual(start)
})

// When a click lands on the overlay window itself, Windows can drop its button-down (Chromium answers WM_MOUSEACTIVATE for a window
// that never takes focus with "don't activate and eat it"): only the moves, with the button held, and the button-up reach the page.
// Through the DevTools protocol this sends exactly that, never a press.
test('a tile still drags, and a toolbar entry still clicks, when Windows drops the button-down', async ({
  launch
}) => {
  const { page } = await startEditing(launch)
  const cdp = await page.context().newCDPSession(page)
  const send = (
    type: 'mouseMoved' | 'mouseReleased',
    x: number,
    y: number,
    held: boolean
  ): Promise<unknown> =>
    cdp.send('Input.dispatchMouseEvent', {
      type,
      x,
      y,
      button: type === 'mouseReleased' || held ? 'left' : 'none',
      buttons: held ? 1 : 0,
      clickCount: type === 'mouseReleased' ? 1 : 0
    })

  const handle = await page.getByTestId('frame-damage-handle').boundingBox()
  if (handle === null) throw new Error('damage has no title bar to drag by')
  const start = { x: handle.x + 40, y: handle.y + handle.height / 2 }
  const before = await cornerOf(page.getByTestId('frame-damage'))
  await send('mouseMoved', start.x, start.y, false)
  for (let step = 1; step <= 10; step++) {
    await send('mouseMoved', start.x - 16 * step, start.y + 8 * step, true)
  }
  await send('mouseReleased', start.x - 160, start.y + 80, false)

  await expect.poll(() => cornerOf(page.getByTestId('frame-damage'))).not.toEqual(before)
  expect((await cornerOf(page.getByTestId('frame-damage'))).x).toBeLessThan(before.x)
  await expect(page.getByTestId('input-counters')).toContainText('down 0')

  const cards = await page
    .getByRole('navigation', { name: 'Overlay pages' })
    .getByRole('button', { name: 'Cards' })
    .boundingBox()
  if (cards === null) throw new Error('the toolbar has no Cards entry')
  await send('mouseMoved', cards.x + 20, cards.y + cards.height / 2, false)
  await send('mouseReleased', cards.x + 20, cards.y + cards.height / 2, false)

  await expect(page.getByRole('region', { name: 'Cards, full view' })).toBeVisible()
})

test('the edit bar takes the mouse only on its buttons, so a tile dropped under its text can still be grabbed', async ({
  launch
}) => {
  const { page } = await startEditing(launch)

  const hit = await page.evaluate(() => {
    const centre = (element: Element): [number, number] => {
      const box = element.getBoundingClientRect()
      return [box.x + box.width / 2, box.y + box.height / 2]
    }
    const hint = document.querySelector('.edit-bar__hint') as Element
    const reset = Array.from(document.querySelectorAll('.edit-bar__button')).find(
      (button) => button.textContent === 'Reset layout'
    ) as Element
    const [hintX, hintY] = centre(hint)
    const [resetX, resetY] = centre(reset)
    return {
      overHint: document.elementFromPoint(hintX, hintY)?.closest('.edit-bar') !== null,
      overButton: document.elementFromPoint(resetX, resetY)?.closest('button') !== null
    }
  })

  expect(hit).toEqual({ overHint: false, overButton: true })
})

test('each display keeps its own layout', async ({ launch }) => {
  const { app, page } = await startEditing(launch)
  await page.getByRole('button', { name: 'Hide Deck' }).click()
  await expect(page.getByTestId('frame-deck')).toHaveCount(0)

  await setDisplayKey(app, 'e2e-second-display')
  await expect(page.getByTestId('frame-deck')).toBeVisible() // a display with no saved layout starts at the default

  await setDisplayKey(app, null)
  await expect(page.getByTestId('frame-deck')).toHaveCount(0)
})
