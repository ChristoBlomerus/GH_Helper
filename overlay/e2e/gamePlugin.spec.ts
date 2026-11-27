import { mkdtempSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { expect, gamePluginLines, test } from './fixtures'

const CHECKING = ['Checking the game…']

test('the tray’s Game plugin lines come from the real host: a game folder without the plugin', async ({
  launch,
  userData
}) => {
  // A folder the host accepts as a game (it only looks for GH.exe), with no BepInEx and no plugin in it.
  const game = mkdtempSync(join(tmpdir(), 'ghcoach-e2e-game-'))
  try {
    writeFileSync(join(game, 'GH.exe'), '')
    writeFileSync(join(userData, 'settings.json'), JSON.stringify({ v: 1, gameDir: game }))

    const app = await launch()
    await app.firstWindow() // the test hook exists once startup has finished

    await expect.poll(() => gamePluginLines(app), { timeout: 15_000 }).not.toEqual(CHECKING)
    expect(await gamePluginLines(app)).toEqual([
      `Game: ${game}`,
      'BepInEx not installed',
      'GhCoach plugin not installed'
    ])
  } finally {
    rmSync(game, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 })
  }
})

test('a chosen folder with no GH.exe in it is reported as such', async ({ launch, userData }) => {
  const empty = mkdtempSync(join(tmpdir(), 'ghcoach-e2e-nogame-'))
  try {
    writeFileSync(join(userData, 'settings.json'), JSON.stringify({ v: 1, gameDir: empty }))

    const app = await launch()
    await app.firstWindow() // the test hook exists once startup has finished

    await expect.poll(() => gamePluginLines(app), { timeout: 15_000 }).not.toEqual(CHECKING)
    expect(await gamePluginLines(app)).toEqual([`GH.exe was not found in ${empty}.`])
  } finally {
    rmSync(empty, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 })
  }
})
