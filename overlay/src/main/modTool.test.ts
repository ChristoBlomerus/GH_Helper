// @vitest-environment node
import { describe, expect, test, vi, type Mock } from 'vitest'
import { createModTool, type ModTool, type RunProcess } from './modTool'

const STATUS = {
  gameDirectory: 'D:\\Steam\\steamapps\\common\\Gloomhaven',
  gameFound: true,
  gameRunning: false,
  loader: 'BepInEx5',
  loaderVersion: '5.4.23.6',
  conflictReason: null,
  pluginInstalled: true,
  pluginVersion: '0.2.0',
  bepInExAddedByGhCoach: false,
  manifestError: null
}

interface Rig {
  run: Mock<RunProcess>
  mod: ModTool
}

function rig(stdout: string, exitCode = 0, gameDir: string | null = null): Rig {
  const run = vi.fn<RunProcess>(async () => ({ exitCode, stdout }))
  return {
    run,
    mod: createModTool({ command: 'C:\\app\\host\\GhCoach.Host.exe', run, gameDir: () => gameDir })
  }
}

describe('status', () => {
  test('runs the host with mod status --json and reads the status', async () => {
    const { run, mod } = rig(`${JSON.stringify(STATUS)}\n`)

    const answer = await mod.status()

    expect(run).toHaveBeenCalledWith(
      'C:\\app\\host\\GhCoach.Host.exe',
      ['mod', 'status', '--json'],
      expect.any(Number)
    )
    expect(answer).toEqual({ ok: true, status: STATUS })
  })

  test('passes the chosen game folder, and only a drive path', async () => {
    const chosen = rig(JSON.stringify(STATUS), 0, 'E:\\Games\\Gloomhaven')
    await chosen.mod.status()
    expect(chosen.run.mock.calls[0][1]).toEqual([
      'mod',
      'status',
      '--json',
      '--game-dir',
      'E:\\Games\\Gloomhaven'
    ])

    const odd = rig(JSON.stringify(STATUS), 0, '--force')
    await odd.mod.status()
    expect(odd.run.mock.calls[0][1]).toEqual(['mod', 'status', '--json'])
  })

  test('a folder with no game in it is a status too (the host exits with 3 but still says what it saw)', async () => {
    const { mod } = rig(JSON.stringify({ ...STATUS, gameFound: false }), 3)

    const answer = await mod.status()

    expect(answer.ok && answer.status.gameFound).toBe(false)
  })

  test('says the game was not found when the host cannot find it through Steam', async () => {
    const { mod } = rig(
      JSON.stringify({
        outcome: 'GameNotFound',
        message: 'Gloomhaven wasn’t found through Steam.',
        status: null,
        exitCode: 3
      }),
      3
    )

    expect(await mod.status()).toEqual({
      ok: false,
      outcome: 'GameNotFound',
      message: 'Gloomhaven wasn’t found through Steam.'
    })
  })

  test('an unknown loader is read as another one, so it is treated as a conflict', async () => {
    const { mod } = rig(JSON.stringify({ ...STATUS, loader: 'MelonLoader' }))

    const answer = await mod.status()

    expect(answer.ok && answer.status.loader).toBe('Other')
  })

  test.each([
    ['nothing at all', ''],
    ['text that is not JSON', 'Unhandled exception. System.Foo'],
    ['JSON of another shape', '{"hello":"world"}'],
    ['a status missing a field', JSON.stringify({ gameFound: true })]
  ])('reports a failure for %s', async (_name, stdout) => {
    const { mod } = rig(stdout, 1)

    const answer = await mod.status()

    expect(answer.ok).toBe(false)
    expect(!answer.ok && answer.outcome).toBe('Failed')
  })

  test('reports a failure when the host cannot be started', async () => {
    const run = vi.fn<RunProcess>(async () => {
      throw new Error('spawn ENOENT')
    })
    const mod = createModTool({ command: 'x', run, gameDir: () => null })

    const answer = await mod.status()

    expect(answer).toEqual({
      ok: false,
      outcome: 'Failed',
      message: expect.stringContaining('spawn ENOENT')
    })
  })

  test('reads only the last line, in case something was printed before the JSON', async () => {
    const { mod } = rig(`warming up\n${JSON.stringify(STATUS)}\n`)

    expect((await mod.status()).ok).toBe(true)
  })
})

describe('install and remove', () => {
  const result = (outcome: string, message: string): string =>
    JSON.stringify({ outcome, message, status: STATUS, exitCode: 0 })

  test('install runs mod install --json and gives the result', async () => {
    const { run, mod } = rig(result('Installed', 'Installed GhCoach 0.2.0.'))

    const done = await mod.install()

    expect(run.mock.calls[0][1]).toEqual(['mod', 'install', '--json'])
    expect(done).toMatchObject({ outcome: 'Installed', message: 'Installed GhCoach 0.2.0.' })
    expect(done.status?.pluginVersion).toBe('0.2.0')
  })

  test('install can be told which folder to use, which wins over the one in the settings', async () => {
    const { run, mod } = rig(result('Installed', 'ok'), 0, 'E:\\Settings\\Folder')

    await mod.install({ gameDir: 'D:\\Offered\\Folder' })

    expect(run.mock.calls[0][1]).toEqual([
      'mod',
      'install',
      '--json',
      '--game-dir',
      'D:\\Offered\\Folder'
    ])
  })

  test('a folder to install into that is not a drive or network path is dropped, not passed on', async () => {
    const { run, mod } = rig(result('Installed', 'ok'))

    await mod.install({ gameDir: '--bundle' })

    expect(run.mock.calls[0][1]).toEqual(['mod', 'install', '--json'])
  })

  test('only a drive path of the settings goes to the host as the game folder', async () => {
    const network = rig(JSON.stringify(STATUS), 0, '\\\\server\\share\\Gloomhaven')

    await network.mod.status()

    expect(network.run.mock.calls[0][1]).toEqual(['mod', 'status', '--json'])
  })

  test('status gets a short time, install and remove a long one that is never cut short mid-copy', async () => {
    const { run, mod } = rig(result('Installed', 'ok'))
    run.mockResolvedValue({ exitCode: 0, stdout: JSON.stringify(STATUS) })

    await mod.status()
    run.mockResolvedValue({ exitCode: 0, stdout: result('Installed', 'ok') })
    await mod.install()
    await mod.remove()

    const [status, install, remove] = run.mock.calls.map((call) => call[2] as number)
    expect(status).toBeLessThanOrEqual(60_000)
    expect(install).toBeGreaterThanOrEqual(5 * 60_000)
    expect(remove).toBeGreaterThanOrEqual(5 * 60_000)
  })

  test('install can be forced', async () => {
    const { run, mod } = rig(result('Updated', 'ok'))

    await mod.install({ force: true })

    expect(run.mock.calls[0][1]).toEqual(['mod', 'install', '--json', '--force'])
  })

  test('remove runs mod remove --json', async () => {
    const { run, mod } = rig(result('Removed', 'Removed GhCoach.'))

    expect((await mod.remove()).outcome).toBe('Removed')
    expect(run.mock.calls[0][1]).toEqual(['mod', 'remove', '--json'])
  })

  test('a refusal comes back as its outcome, with the message to show', async () => {
    const { mod } = rig(result('GameRunning', 'Close Gloomhaven first.'), 4)

    expect(await mod.install()).toMatchObject({
      outcome: 'GameRunning',
      message: 'Close Gloomhaven first.'
    })
  })

  test('an answer that cannot be read is a failure, with what the host printed in the message', async () => {
    const { mod } = rig('boom', 1)

    const done = await mod.install()

    expect(done.outcome).toBe('Failed')
    expect(done.message).toContain('boom')
  })

  test('an install that was stopped for taking too long says the game folder may be half changed, and leaves out the command line', async () => {
    const run = vi.fn<RunProcess>(async () => {
      throw Object.assign(new Error('Command failed: C:\\Apps\\host.exe mod install --json'), {
        killed: true
      })
    })
    const mod = createModTool({ command: 'x', run, gameDir: () => null })

    const done = await mod.install()

    expect(done.outcome).toBe('Failed')
    expect(done.message).toMatch(/took too long/)
    expect(done.message).toMatch(/partly changed/)
    expect(done.message).not.toContain('C:\\Apps')
  })

  test('a host that could not be started is named by its error code, not its command line', async () => {
    const run = vi.fn<RunProcess>(async () => {
      throw Object.assign(new Error('spawn C:\\Apps\\host.exe ENOENT'), { code: 'ENOENT' })
    })
    const mod = createModTool({ command: 'x', run, gameDir: () => null })

    const answer = await mod.status()

    expect(!answer.ok && answer.message).toBe('The GhCoach host could not be run (ENOENT).')
  })

  test('a very long message is cut short', async () => {
    const { mod } = rig(result('Failed', 'x'.repeat(10_000)), 1)

    expect((await mod.install()).message.length).toBeLessThanOrEqual(2000)
  })
})
