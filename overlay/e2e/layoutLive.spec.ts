import { join } from 'node:path'
import { expect, setMode, test } from './fixtures'

// A real journal (hundreds of snapshots), replayed at a pace that keeps new tile state arriving the whole time the test runs.
const REAL_JOURNAL = join(__dirname, '..', '..', 'captures', 'raw', '2026-11-19-journal-4.ndjson')

test('a tile can be moved and resized while the game keeps sending state', async ({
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

  // Move: hold the tile for a while in the middle of the drag, with new state arriving.
  const frame = page.getByTestId('frame-support')
  const before = await frame.boundingBox()
  const box = await handle.boundingBox()
  if (before === null || box === null) throw new Error('the tile has no box')
  const start = { x: box.x + 40, y: box.y + box.height / 2 }
  await page.mouse.move(start.x, start.y)
  await page.mouse.down()
  await page.mouse.move(start.x - 96, start.y - 32, { steps: 20 })
  await page.waitForTimeout(1500)
  await page.mouse.move(start.x - 192, start.y - 64, { steps: 20 })
  await page.mouse.up()
  const moved = await frame.boundingBox()
  expect(moved?.x).toBe(before.x - 192)
  // Where Support starts depends on how tall the display is: under 1096 px it opens a second column at the top, and then the tile
  // stops at the edge of the screen instead of going 64 px up.
  expect(moved?.y).toBe(Math.max(0, before.y - 64))

  // Resize from the corner, still with state arriving. The tile sits clear of the other tiles and of the screen edge.
  const corner = await page.getByTestId('frame-support-corner').boundingBox()
  if (corner === null || moved === null) throw new Error('the tile has no corner')
  await page.mouse.move(corner.x + 9, corner.y + 9)
  await page.mouse.down()
  await page.mouse.move(corner.x + 9 + 32, corner.y + 9 + 24, { steps: 20 })
  await page.mouse.up()
  const resized = await frame.boundingBox()
  expect(resized?.width).toBe(moved.width + 32)
  expect(resized?.height).toBe(moved.height + 24)

  // The replay really was moving the whole time.
  await expect.poll(async () => phase.textContent(), { timeout: 5000 }).not.toBe(phaseBefore)
})
