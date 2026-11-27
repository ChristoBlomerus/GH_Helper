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
