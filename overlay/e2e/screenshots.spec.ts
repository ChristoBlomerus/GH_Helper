import type { Page } from '@playwright/test'
import { mkdirSync } from 'node:fs'
import { join } from 'node:path'
import { ask, expect, setMode, test } from './fixtures'

// Photographs the tiles in view mode and edit mode, and the Cards full view, for design review. Not part of the normal run:
//   $env:GHCOACH_SCREENSHOTS = '1'; npx playwright test screenshots
// The pictures land in docs/screenshots/, or in GHCOACH_SCREENSHOTS_DIR when that is set (the overlay window is transparent, so a
// stand-in for the game is painted behind it).
test.skip(
  process.env.GHCOACH_SCREENSHOTS !== '1',
  'set GHCOACH_SCREENSHOTS=1 to take the screenshots'
)

const OUT_DIR =
  process.env.GHCOACH_SCREENSHOTS_DIR ?? join(__dirname, '..', '..', 'docs', 'screenshots')
const GAME_BACKDROP = 'linear-gradient(135deg, #3b4a36 0%, #26301f 55%, #4a3b28 100%)'

/** The page's CSP refuses injected style tags; setting a style property from script is allowed. */
async function paintGameBackdrop(page: Page): Promise<void> {
  await page.evaluate((background) => {
    document.documentElement.style.setProperty('background', background, 'important')
  }, GAME_BACKDROP)
}

test('the What next? tile once it is answered, and its full view', async ({ launch }) => {
  mkdirSync(OUT_DIR, { recursive: true })
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'fakeHost.cjs')}"`
  })
  const page = await app.firstWindow()
  await paintGameBackdrop(page)
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')

  await ask(app)
  await expect(page.getByTestId('tile-ask')).toContainText('Reckless Offensive')
  await page.screenshot({ path: join(OUT_DIR, 'ask-view-mode.png') })

  await setMode(app, 'edit')
  await page
    .getByRole('navigation', { name: 'Overlay pages' })
    .getByRole('button', { name: 'What next?' })
    .click()
  await expect(page.getByRole('region', { name: 'What next?, full view' })).toBeVisible()
  await page.screenshot({ path: join(OUT_DIR, 'ask-full-view.png') })
})

test('view mode, edit mode and the Cards full view with every tile filled in', async ({
  launch
}) => {
  mkdirSync(OUT_DIR, { recursive: true })
  const app = await launch({
    hostPath: process.execPath,
    hostArgs: `"${join(__dirname, 'screenshotHost.cjs')}"`
  })
  const page = await app.firstWindow()
  await paintGameBackdrop(page)
  await expect(page.getByTestId('scenario-round')).toHaveText('Round 5')

  await page.screenshot({ path: join(OUT_DIR, 'm5-view-mode.png') })

  await setMode(app, 'edit')
  await expect(page.getByTestId('frame-board')).toBeVisible()
  await page.screenshot({ path: join(OUT_DIR, 'm5-edit-mode.png') })

  await page
    .getByRole('navigation', { name: 'Overlay pages' })
    .getByRole('button', { name: 'Cards' })
    .click()
  await expect(page.getByRole('region', { name: 'Cards, full view' })).toBeVisible()
  await page.screenshot({ path: join(OUT_DIR, 'cards-full-view.png') })

  // A tile with no full view of its own: the tile itself, larger.
  await page
    .getByRole('navigation', { name: 'Overlay pages' })
    .getByRole('button', { name: 'Damage' })
    .click()
  await expect(page.getByRole('region', { name: 'Damage, full view' })).toBeVisible()
  await page.screenshot({ path: join(OUT_DIR, 'damage-full-view.png') })
})
