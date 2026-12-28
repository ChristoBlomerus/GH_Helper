import { join } from 'node:path'
import type { Page } from '@playwright/test'
import { expect, setMode, test } from './fixtures'

// A real journal (hundreds of snapshots), replayed at a pace that keeps new tile state arriving the whole time the test runs.
const REAL_JOURNAL = join(__dirname, '..', '..', 'captures', 'raw', '2026-11-19-journal-4.ndjson')

/**
 * The tile's box once it has held still for a moment. The tiles flow again as their measured heights arrive (tileFit.spec.ts) and the
 * replay keeps changing them, so a box taken at once can be out of date by the time the mouse goes down.
 */
async function settledBox(
  page: Page,
  testId: string
): Promise<{ x: number; y: number; width: number; height: number }> {
  const frame = page.getByTestId(testId)
  let last = await frame.boundingBox()
  for (let tries = 0; tries < 40; tries++) {
    await page.waitForTimeout(250)
    const now = await frame.boundingBox()
    const held = last !== null && now !== null && now.x === last.x && now.y === last.y
    last = now
    if (held && now !== null) return now
  }
  if (last === null) throw new Error(`${testId} has no box`)
  return last
}

test('a tile can be resized and moved while the game keeps sending state', async ({
  launch,
  userData
}) => {
  const app = await launch({
    hostArgs: `replay --journal "${REAL_JOURNAL}" --phase-delay-ms 60 --rules "${join(userData, 'no-rules')}"`
  })
  const page = await app.firstWindow()
  await expect(page.getByTestId('scenario-round')).toBeVisible()
  await setMode(app, 'edit')
  const handle = page.getByTestId('frame-support-handle')
  await expect(handle).toBeVisible()
  const phase = page.getByTestId('scenario-phase')
  const phaseBefore = await phase.textContent()
  const frame = page.getByTestId('frame-support')

  // Resize from the corner first, with state arriving. A tile where the flow put it has no other tile over its corner; after a move it
  // can have (the tiles that flowed there paint over it), and then the corner cannot be taken.
  const start = await settledBox(page, 'frame-support')
  const corner = await page.getByTestId('frame-support-corner').boundingBox()
  if (corner === null) throw new Error('the tile has no corner')
  await page.mouse.move(corner.x + 9, corner.y + 9)
  await page.mouse.down()
  await page.mouse.move(corner.x + 9 + 32, corner.y + 9 + 24, { steps: 20 })
  await page.mouse.up()
  const resized = await frame.boundingBox()
  expect(resized?.width).toBe(start.width + 32)
  expect(resized?.height).toBe(start.height + 24)

  // Move: hold the tile for a while in the middle of the drag, with new state arriving.
  const before = await settledBox(page, 'frame-support')
  const box = await handle.boundingBox()
  if (box === null) throw new Error('the tile has no box')
  const grab = { x: box.x + 40, y: box.y + box.height / 2 }
  await page.mouse.move(grab.x, grab.y)
  await page.mouse.down()
  await page.mouse.move(grab.x - 96, grab.y - 32, { steps: 20 })
  await page.waitForTimeout(1500)
  await page.mouse.move(grab.x - 192, grab.y - 64, { steps: 20 })
  await page.mouse.up()
  const moved = await frame.boundingBox()
  expect(moved?.x).toBe(before.x - 192)
  // Where Support starts depends on how tall the display is: under 1096 px it opens a second column at the top, and then the tile
  // stops at the edge of the screen instead of going 64 px up.
  expect(moved?.y).toBe(Math.max(0, before.y - 64))

  // The replay really was moving the whole time.
  await expect.poll(async () => phase.textContent(), { timeout: 5000 }).not.toBe(phaseBefore)
})
