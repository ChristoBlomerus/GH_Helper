import { join } from 'node:path'
import { expect, setDisplaySize, test } from './fixtures'

// docs/phase-4-plan.md §4b: a tile shows all of its data. The stand-in host sends the busiest state there is, a party of four with four
// summons and three objectives (from journal 1712), and every tile is measured at the sizes the overlay is used on. The display's size is
// the one the layout is told, so the tiles are laid out as on that display, whatever the screen the test runs on.
const SIZES = [
  { width: 2560, height: 1440 },
  { width: 1920, height: 1080 }
]
const SCREEN_MARGIN = 16
/** The height a tile reaches when its content is taller than the display: it scrolls then, and shows a fade (§4b decision 2). */
const TALLEST = (height: number): number => height - 2 * SCREEN_MARGIN

interface Measured {
  id: string
  width: number
  height: number
  scrollWidth: number
  clientWidth: number
  scrollHeight: number
  clientHeight: number
  more: boolean
}

for (const size of SIZES) {
  test(`every tile shows all of its data on a ${size.width}x${size.height} display`, async ({
    launch
  }) => {
    const app = await launch({
      hostPath: process.execPath,
      hostArgs: `"${join(__dirname, 'fakeHost.cjs')}" --state state-four-full.json`
    })
    const page = await app.firstWindow()
    await expect(page.getByTestId('scenario-round')).toBeVisible({ timeout: 20_000 })
    await setDisplaySize(app, size.width, size.height)
    // The tiles take their measured heights at once, and flow again within a second after that.
    await expect(page.getByTestId('frame-support')).toBeVisible()
    await page.waitForTimeout(1500)

    const tiles = await page.evaluate((): Measured[] =>
      Array.from(document.querySelectorAll('section.tile-frame__panel')).map((element) => {
        const panel = element as HTMLElement
        const body = panel.querySelector('.tile-frame__body') as HTMLElement
        return {
          id: panel.dataset['testid'] ?? '?',
          width: panel.offsetWidth,
          height: panel.offsetHeight,
          scrollWidth: body.scrollWidth,
          clientWidth: body.clientWidth,
          scrollHeight: body.scrollHeight,
          clientHeight: body.clientHeight,
          more: panel.closest('.tile-frame--more') !== null
        }
      })
    )

    expect(tiles.length).toBeGreaterThanOrEqual(9)
    // Every tile is checked before the test says anything, so one run measures them all (the widths in layout.ts come from this).
    const problems: string[] = []
    for (const tile of tiles) {
      const seen = `${tile.id}: ${tile.width}x${tile.height}, content ${tile.scrollWidth}x${tile.scrollHeight} in ${tile.clientWidth}x${tile.clientHeight}`
      if (tile.scrollWidth > tile.clientWidth) problems.push(`cut off on the right: ${seen}`)
      if (tile.height < TALLEST(size.height) - 8) {
        if (tile.scrollHeight > tile.clientHeight + 1)
          problems.push(`cut off at the bottom: ${seen}`)
        if (tile.more) problems.push(`says there is more, but shows everything: ${seen}`)
      } else if (!tile.more) {
        // Taller than the display: it scrolls, and says so.
        problems.push(`cut off without a sign: ${seen}`)
      }
    }
    expect(problems).toEqual([])
  })
}
