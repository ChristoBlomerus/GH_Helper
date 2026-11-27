// @vitest-environment node
import { describe, expect, test } from 'vitest'
import type { ModStatus } from './modSchemas'
import { adviseOnMod, compareVersions, describeModStatus, isOlder } from './modPrompt'
import type { ModStatusAnswer } from './modTool'

const GAME = 'D:\\Steam\\steamapps\\common\\Gloomhaven'

function status(overrides: Partial<ModStatus> = {}): ModStatus {
  return {
    gameDirectory: GAME,
    gameFound: true,
    gameRunning: false,
    loader: 'BepInEx5',
    loaderVersion: '5.4.23.6',
    conflictReason: null,
    pluginInstalled: true,
    pluginVersion: '0.2.0',
    bepInExAddedByGhCoach: false,
    manifestError: null,
    ...overrides
  }
}
const found = (overrides: Partial<ModStatus> = {}): ModStatusAnswer => ({
  ok: true,
  status: status(overrides)
})
const MISSING = { pluginInstalled: false, pluginVersion: null }
const OLD = { pluginVersion: '0.1.0' }

describe('compareVersions', () => {
  test.each([
    ['0.2.0', '0.2.0', 0],
    ['0.2.0', '0.10.0', -1],
    ['1.0.0', '0.99.99', 1],
    ['0.2.1', '0.2.0', 1],
    ['0.2', '0.2.0', 0],
    ['0.2.0+abc123', '0.2.0', 0],
    ['0.3.0-test', '0.2.9', 1]
  ])('%s against %s is %i', (a, b, expected) => {
    expect(Math.sign(compareVersions(a, b) as number)).toBe(expected)
  })

  test('is null when either is not a version', () => {
    expect(compareVersions('abc', '0.2.0')).toBeNull()
    expect(compareVersions('0.2.0', '')).toBeNull()
  })
})

describe('isOlder', () => {
  test('is true for an older installed version, false for the same or a newer one (a test build stays)', () => {
    expect(isOlder('0.1.9', '0.2.0')).toBe(true)
    expect(isOlder('0.2.0', '0.2.0')).toBe(false)
    expect(isOlder('0.3.0', '0.2.0')).toBe(false)
  })

  test('treats a missing installed version as older, and a bundled one that cannot be read as nothing to update to', () => {
    expect(isOlder(null, '0.2.0')).toBe(true)
    expect(isOlder('0.1.0', 'abc')).toBe(false)
  })
})

describe('adviseOnMod', () => {
  test('offers to install when the plugin is not there', () => {
    expect(adviseOnMod(found({ pluginInstalled: false, pluginVersion: null }), '0.2.0')).toEqual({
      kind: 'offer',
      action: 'install',
      gameDir: GAME,
      installedVersion: null,
      bundledVersion: '0.2.0'
    })
  })

  test('offers to update when the plugin is older than the bundled one', () => {
    expect(adviseOnMod(found({ pluginVersion: '0.1.0' }), '0.2.0')).toEqual({
      kind: 'offer',
      action: 'update',
      gameDir: GAME,
      installedVersion: '0.1.0',
      bundledVersion: '0.2.0'
    })
  })

  test('is ready when the plugin is current or newer', () => {
    expect(adviseOnMod(found(), '0.2.0')).toEqual({ kind: 'ready' })
    expect(adviseOnMod(found({ pluginVersion: '0.3.0-test' }), '0.2.0')).toEqual({ kind: 'ready' })
  })

  test('is ready when there is no bundled plugin to compare with (running from the repository)', () => {
    expect(adviseOnMod(found({ pluginInstalled: false }), null)).toEqual({ kind: 'ready' })
  })

  test('says to wait when the game is running and there is something to install or update', () => {
    expect(adviseOnMod(found({ pluginInstalled: false, gameRunning: true }), '0.2.0')).toEqual({
      kind: 'game-running',
      action: 'install'
    })
    expect(adviseOnMod(found({ pluginVersion: '0.1.0', gameRunning: true }), '0.2.0')).toEqual({
      kind: 'game-running',
      action: 'update'
    })
  })

  test('says nothing about a running game when the plugin is already current', () => {
    expect(adviseOnMod(found({ gameRunning: true }), '0.2.0')).toEqual({ kind: 'ready' })
  })

  test('is blocked by another mod loader when there is something to install, with the host’s reason', () => {
    expect(
      adviseOnMod(
        found({ ...MISSING, loader: 'Other', conflictReason: 'MelonLoader is installed.' }),
        '0.2.0'
      )
    ).toEqual({ kind: 'blocked', action: 'install', reason: 'MelonLoader is installed.' })
  })

  test('is blocked by another loader even when the host gave no reason, and says update for an older plugin', () => {
    const advice = adviseOnMod(found({ ...OLD, loader: 'Other' }), '0.2.0')

    expect(advice).toMatchObject({ kind: 'blocked', action: 'update' })
  })

  test('is blocked by a manifest that cannot be read', () => {
    expect(
      adviseOnMod(found({ ...MISSING, manifestError: 'install.json is damaged.' }), '0.2.0')
    ).toEqual({ kind: 'blocked', action: 'install', reason: 'install.json is damaged.' })
  })

  test('is ready, not blocked, when the plugin is current and another loader turns up: there is nothing to do', () => {
    expect(
      adviseOnMod(found({ loader: 'Other', conflictReason: 'MelonLoader is installed.' }), '0.2.0')
    ).toEqual({ kind: 'ready' })
  })

  test('says the game was not found, for a folder without GH.exe and for Steam not knowing it', () => {
    expect(adviseOnMod(found({ gameFound: false }), '0.2.0')).toEqual({
      kind: 'game-not-found',
      message: `GH.exe was not found in ${GAME}.`
    })
    expect(
      adviseOnMod({ ok: false, outcome: 'GameNotFound', message: 'Not through Steam.' }, '0.2.0')
    ).toEqual({ kind: 'game-not-found', message: 'Not through Steam.' })
  })

  test('says the check could not be done when the host failed', () => {
    expect(adviseOnMod({ ok: false, outcome: 'Failed', message: 'It broke.' }, '0.2.0')).toEqual({
      kind: 'unavailable',
      message: 'It broke.'
    })
  })
})

describe('describeModStatus', () => {
  test('says it is still checking before there is an answer', () => {
    expect(describeModStatus(null)).toEqual(['Checking the game…'])
  })

  test('shows the game folder, BepInEx and the plugin', () => {
    expect(describeModStatus(found())).toEqual([
      `Game: ${GAME}`,
      'BepInEx 5.4.23.6',
      'GhCoach plugin 0.2.0'
    ])
  })

  test('says what is missing', () => {
    expect(
      describeModStatus(
        found({ loader: 'None', loaderVersion: null, pluginInstalled: false, pluginVersion: null })
      )
    ).toEqual([`Game: ${GAME}`, 'BepInEx not installed', 'GhCoach plugin not installed'])
  })

  test('says when another mod loader is there, and when the game is running', () => {
    const lines = describeModStatus(
      found({ loader: 'Other', conflictReason: 'MelonLoader is installed.', gameRunning: true })
    )

    expect(lines).toContain('MelonLoader is installed.')
    expect(lines).toContain('The game is running')
  })

  test('shows why there is no status', () => {
    expect(
      describeModStatus({ ok: false, outcome: 'GameNotFound', message: 'Not found.' })
    ).toEqual(['Not found.'])
    expect(describeModStatus(found({ gameFound: false }))).toEqual([
      `GH.exe was not found in ${GAME}.`
    ])
  })
})
