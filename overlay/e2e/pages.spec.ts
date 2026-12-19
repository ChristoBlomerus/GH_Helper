import { join } from 'node:path'
import type { Locator } from '@playwright/test'
import { expect, setMode, test } from './fixtures'

type Box = { x: number; y: number; width: number; height: number }

async function boxOf(element: Locator): Promise<Box> {
  const box = await element.boundingBox()
  if (box === null) throw new Error('the element has no box on the page')
  return box
}

test('Shift+F9 opens the toolbar on Home, a tile’s entry opens its full view beside it, and the view stays up until Home', async ({
  launch
}) => {
  const app = await launch()
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  const toolbar = page.getByRole('navigation', { name: 'Overlay pages' })
  await expect(toolbar).toHaveCount(0)

  await setMode(app, 'edit')
  await expect(toolbar.getByRole('button', { name: 'Home' })).toHaveAttribute(
    'aria-current',
    'page'
  )

  // A real click: the toolbar's panel lets the mouse through to the tiles, its buttons take it.
  await toolbar.getByRole('button', { name: 'Cards' }).click()
  const full = page.getByRole('region', { name: 'Cards, full view' })
  await expect(full).toBeVisible()
  await expect(page.getByTestId('frame-board')).toHaveCount(0)
  await expect(page.getByRole('complementary', { name: 'Edit layout' })).toHaveCount(0)
  const bar = await boxOf(toolbar)
  const view = await boxOf(full)
  expect(view.x).toBeGreaterThan(bar.x + bar.width)
  // See-through, so the board shows behind it.
  expect(await full.evaluate((element) => getComputedStyle(element).backgroundColor)).toMatch(
    /, 0\.84\)$/
  )

  // Back in the game the full view stays, without the toolbar.
  await setMode(app, 'view')
  await expect(full).toBeVisible()
  await expect(toolbar).toHaveCount(0)
  await expect(page.getByTestId('frame-board')).toHaveCount(0)

  await setMode(app, 'edit')
  await expect(toolbar.getByRole('button', { name: 'Cards' })).toHaveAttribute(
    'aria-current',
    'page'
  )
  await toolbar.getByRole('button', { name: 'Home' }).click()
  await expect(page.getByTestId('frame-board-handle')).toBeVisible()

  await setMode(app, 'view')
  await expect(full).toHaveCount(0)
  await expect(page.getByTestId('frame-board')).toBeVisible()
})

test('the toolbar carries the tray’s cards shared choice: Yours until another is chosen, and no choice without the game plugin', async ({
  launch
}) => {
  const app = await launch()
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await setMode(app, 'edit')

  const sharing = page.getByRole('group', { name: 'Cards shared' })
  await expect(sharing.getByRole('button')).toHaveText(['Yours', 'Everyone’s', 'Nobody’s'])
  await expect(sharing.getByRole('button', { name: 'Yours' })).toHaveAttribute(
    'aria-pressed',
    'true'
  )
  // Whether a choice can be made depends on the game plugin being in place; the hint and the buttons say the same thing.
  const hint = sharing.getByText('Needs the game plugin: install it first')
  if ((await hint.count()) > 0) {
    await expect(sharing.getByRole('button', { name: 'Everyone’s' })).toBeDisabled()
  } else {
    await expect(sharing.getByRole('button', { name: 'Everyone’s' })).toBeEnabled()
  }
})

test('the Review starts hidden, its page lists every round the host judged, and the edit bar brings the tile back', async ({
  launch
}) => {
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'fakeHost.cjs')}" --state state.json`
  })
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await expect(page.getByTestId('frame-review')).toHaveCount(0)

  await setMode(app, 'edit')
  const toolbar = page.getByRole('navigation', { name: 'Overlay pages' })
  await toolbar.getByRole('button', { name: 'Review' }).click()
  const full = page.getByRole('region', { name: 'Review, full view' })
  await expect(full.getByTestId('review-moment')).toHaveCount(3)
  await expect(full.getByRole('region', { name: 'Round 5' })).toContainText('advice +1.3')
  await expect(full.getByRole('region', { name: 'Round 4' })).toContainText('Advice, as played')
  await expect(full.getByTestId('review-line')).toContainText('As advised 1 of 3')
  // The cards come from the host's catalogue, as in What next?.
  await expect(full.getByTestId('card-face').first()).toContainText('Reckless Offensive')

  await toolbar.getByRole('button', { name: 'Home' }).click()
  await page.getByRole('button', { name: 'Show Review' }).click()
  const tile = page.getByTestId('tile-review')
  await expect(tile).toContainText('Round 5')
  await expect(tile.getByTestId('review-moment')).toHaveCount(2)
})

test('the Key moments start hidden, their page draws the timeline and lists every moment, and the edit bar brings the tile back', async ({
  launch
}) => {
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'fakeHost.cjs')}" --state state.json`
  })
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await expect(page.getByTestId('frame-moments')).toHaveCount(0)

  await setMode(app, 'edit')
  const toolbar = page.getByRole('navigation', { name: 'Overlay pages' })
  await toolbar.getByRole('button', { name: 'Key moments' }).click()
  const full = page.getByRole('region', { name: 'Key moments, full view' })
  await expect(full.getByTestId('moments-timeline')).toBeVisible()
  await expect(full.getByTestId('moment-mark')).toHaveCount(4)
  await expect(full.getByTestId('moment-row')).toHaveCount(4)
  await expect(full).toContainText('kept them in')

  await toolbar.getByRole('button', { name: 'Home' }).click()
  await page.getByRole('button', { name: 'Show Key moments' }).click()
  const tile = page.getByTestId('tile-moments')
  await expect(tile.getByTestId('moment-row')).toHaveCount(3)
  await expect(tile.locator('[data-testid="moment-row"].moment--new')).toContainText('Inox Guard')
  // The golden state has a new record for Berserker, said above the moments (§4l).
  await expect(tile.getByTestId('moments-records')).toContainText(
    'New record: Berserker: Damage dealt 21 (was 18)'
  )
})

test('the Records start hidden, their page tables each character against their bests, and the stars show in the Damage tile', async ({
  launch
}) => {
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'fakeHost.cjs')}" --state state.json`
  })
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await expect(page.getByTestId('frame-records')).toHaveCount(0)
  // The star beside the damage figure needs no page: it is in the tile that is always there.
  await expect(page.getByTestId('record-BerserkerID-damage')).toBeVisible()

  await setMode(app, 'edit')
  const toolbar = page.getByRole('navigation', { name: 'Overlay pages' })
  await toolbar.getByRole('button', { name: 'Records' }).click()
  const full = page.getByRole('region', { name: 'Records, full view' })
  await expect(full.getByTestId('record-row')).toHaveCount(1)
  const damage = full.getByTestId('records-row-damage')
  await expect(damage).toContainText('Damage dealt')
  await expect(damage).toContainText('scenario-3')
  await expect(full).toContainText('Set against 3 finished scenarios of this campaign.')

  await toolbar.getByRole('button', { name: 'Home' }).click()
  await page.getByRole('button', { name: 'Show Records' }).click()
  await expect(page.getByTestId('tile-records').getByTestId('record-row')).toHaveCount(1)
})

test('the Goal starts hidden, its page shows a group for each objective, and the edit bar brings the tile back', async ({
  launch
}) => {
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'fakeHost.cjs')}" --state state.json`
  })
  const page = await app.firstWindow()
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await expect(page.getByTestId('frame-goal')).toHaveCount(0)

  await setMode(app, 'edit')
  const toolbar = page.getByRole('navigation', { name: 'Overlay pages' })
  await toolbar.getByRole('button', { name: 'Goal' }).click()
  const full = page.getByRole('region', { name: 'Goal, full view' })
  await expect(full.getByTestId('goal-reach')).toContainText('Get to the goal')
  await expect(full.getByTestId('goal-reach-BerserkerID-gained')).toHaveText('+6')
  await expect(full.getByTestId('goal-kill-BerserkerID-share')).toHaveText('90%')

  await toolbar.getByRole('button', { name: 'Home' }).click()
  await page.getByRole('button', { name: 'Show Goal' }).click()
  await expect(page.getByTestId('tile-goal').getByTestId('goal-kill')).toBeVisible()
})
