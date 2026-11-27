import { join } from 'node:path'
import { ask, expect, setMode, test } from './fixtures'

/** Runs the stand-in host that answers an `ask` with the golden advice line, instead of the real one. */
const FAKE_HOST = { hostPath: process.execPath, hostArgs: `"${join(__dirname, 'fakeHost.cjs')}"` }

test('the What next? tile starts out waiting for the key', async ({ launch }) => {
  const page = await (await launch()).firstWindow()

  await expect(page.getByTestId('tile-ask')).toContainText('Press F10')
})

test('the real host answers an ask, and the tile shows its words for a question it cannot answer', async ({
  launch
}) => {
  const app = await launch()
  const page = await app.firstWindow()
  // The replay has gone through the synthetic journal by now, so the rules export (deliberately missing here) is settled.
  await expect(page.getByTestId('scenario-round')).toHaveText('Round 6', { timeout: 15_000 })

  await ask(app)

  await expect(page.getByTestId('tile-ask')).toContainText('rules export folder was not found')
})

test('an answer from the host reaches the tile, checked on its way in, with the plays in order', async ({
  launch
}) => {
  const app = await launch(FAKE_HOST)
  const page = await app.firstWindow()
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')

  await ask(app)

  const tile = page.getByTestId('tile-ask')
  await expect(tile).toContainText('Round 3 · Action selection')
  const plays = tile.getByTestId('ask-play')
  await expect(plays).toHaveCount(2)
  await expect(plays.first()).toContainText('Reckless Offensive top, then Blood Pact bottom')
  await expect(plays.first()).toContainText('4.9 damage')
  await expect(plays.nth(1)).toContainText('Blood Pact top, then Reckless Offensive bottom')
})

test('asking while the overlay is hidden brings it back, so the answer can be seen', async ({
  launch
}) => {
  const app = await launch(FAKE_HOST)
  const page = await app.firstWindow()
  await expect(page.getByTestId('host-state')).toHaveAttribute('data-run-state', 'running')
  await setMode(app, 'hidden')
  await expect(page.locator('main')).toHaveClass(/overlay--hidden/)

  await ask(app)

  await expect(page.locator('main')).toHaveClass(/overlay--view/)
  await expect(page.getByTestId('tile-ask')).toContainText('Reckless Offensive top')
})
