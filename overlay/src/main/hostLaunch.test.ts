// @vitest-environment node
import { join } from 'node:path'
import { describe, expect, it } from 'vitest'
import {
  resolveHostCommand,
  resolveHostLaunch,
  splitArgs,
  type LaunchEnvironment
} from './hostLaunch'
import { DEFAULT_SETTINGS, type Settings } from './settings'

const DATA = 'C:\\Users\\me\\AppData\\Roaming\\ghcoach'

function environment(overrides: Partial<LaunchEnvironment> = {}): LaunchEnvironment {
  return {
    packaged: true,
    resourcesPath: 'C:\\Apps\\GhCoach\\resources',
    appPath: 'C:\\dev\\repo\\overlay',
    dataDir: DATA,
    env: {},
    ...overrides
  }
}

const withSettings = (patch: Partial<Settings>): Settings => ({ ...DEFAULT_SETTINGS, ...patch })

function launched(settings: Settings, env: LaunchEnvironment): { command: string; args: string[] } {
  const result = resolveHostLaunch(settings, env)
  if (result.kind !== 'launch') throw new Error(`expected a launch, got ${result.kind}`)
  return result
}

describe('splitArgs', () => {
  it('splits on whitespace', () => {
    expect(splitArgs('live --journal-dir D:\\j')).toEqual(['live', '--journal-dir', 'D:\\j'])
  })

  it('keeps a quoted value with spaces together and drops the quotes', () => {
    expect(splitArgs('replay --journal "C:\\my files\\j.ndjson" --instant')).toEqual([
      'replay',
      '--journal',
      'C:\\my files\\j.ndjson',
      '--instant'
    ])
  })

  it('treats backslashes as plain characters, so Windows and network paths survive', () => {
    expect(splitArgs('--journal-dir \\\\REALITYWARP-GAM\\BepInEx\\GhCoach')).toEqual([
      '--journal-dir',
      '\\\\REALITYWARP-GAM\\BepInEx\\GhCoach'
    ])
  })

  it('takes the rest of the text for an unterminated quote and ignores extra spaces', () => {
    expect(splitArgs('  a   "b c')).toEqual(['a', 'b c'])
  })

  it('gives nothing for an empty or blank string', () => {
    expect(splitArgs('')).toEqual([])
    expect(splitArgs('   ')).toEqual([])
  })
})

describe('resolveHostLaunch: the program', () => {
  it('runs the host shipped beside the app when packaged', () => {
    const { command } = launched(withSettings({ journalDir: 'D:\\j' }), environment())

    expect(command).toBe(join('C:\\Apps\\GhCoach\\resources', 'host', 'GhCoach.Host.exe'))
  })

  it('runs the Debug build in the repository when not packaged', () => {
    const { command } = launched(
      withSettings({ journalDir: 'D:\\j' }),
      environment({ packaged: false })
    )

    expect(command).toBe(
      join(
        'C:\\dev\\repo\\overlay',
        '..',
        'src',
        'GhCoach.Host',
        'bin',
        'Debug',
        'net10.0',
        'GhCoach.Host.exe'
      )
    )
  })

  it('lets GHCOACH_HOST_PATH point anywhere when not packaged', () => {
    const { command } = launched(
      withSettings({ journalDir: 'D:\\j' }),
      environment({ packaged: false, env: { GHCOACH_HOST_PATH: 'X:\\custom\\host.exe' } })
    )

    expect(command).toBe('X:\\custom\\host.exe')
  })

  it('ignores GHCOACH_HOST_PATH in an installed app, so an environment variable can never pick the program', () => {
    const { command } = launched(
      withSettings({ journalDir: 'D:\\j' }),
      environment({ env: { GHCOACH_HOST_PATH: 'X:\\custom\\host.exe' } })
    )

    expect(command).toBe(join('C:\\Apps\\GhCoach\\resources', 'host', 'GhCoach.Host.exe'))
  })
})

describe('resolveHostCommand (the program the mod commands run too)', () => {
  it('is the installed host when packaged, whatever the environment says', () => {
    expect(resolveHostCommand(environment({ env: { GHCOACH_HOST_PATH: 'X:\\evil.exe' } }))).toBe(
      join('C:\\Apps\\GhCoach\\resources', 'host', 'GhCoach.Host.exe')
    )
  })

  it('is the Debug build in the repository, or GHCOACH_HOST_PATH, when not packaged', () => {
    expect(resolveHostCommand(environment({ packaged: false }))).toBe(
      join(
        'C:\\dev\\repo\\overlay',
        '..',
        'src',
        'GhCoach.Host',
        'bin',
        'Debug',
        'net10.0',
        'GhCoach.Host.exe'
      )
    )
    expect(
      resolveHostCommand(
        environment({ packaged: false, env: { GHCOACH_HOST_PATH: ' X:\\custom\\host.exe ' } })
      )
    ).toBe('X:\\custom\\host.exe')
  })
})

describe('resolveHostLaunch: what it follows', () => {
  it('follows the live journal folder from the settings', () => {
    const { args } = launched(withSettings({ journalDir: 'D:\\journals' }), environment())

    expect(args.slice(0, 3)).toEqual(['live', '--journal-dir', 'D:\\journals'])
  })

  it('always keeps the session files in the data folder and names the ruleset', () => {
    const { args } = launched(
      withSettings({ journalDir: 'D:\\j', ruleset: 'guildmaster' }),
      environment()
    )

    expect(args).toContain('--sessions-dir')
    expect(args[args.indexOf('--sessions-dir') + 1]).toBe(join(DATA, 'sessions'))
    expect(args[args.indexOf('--ruleset') + 1]).toBe('guildmaster')
  })

  it('keeps the records of a live game in the data folder, and none for a replay', () => {
    const live = launched(withSettings({ journalDir: 'D:\\j' }), environment()).args
    const replay = launched(
      withSettings({ journalDir: null }),
      environment({ packaged: false })
    ).args

    expect(live[live.indexOf('--records-dir') + 1]).toBe(join(DATA, 'records'))
    expect(replay[0]).toBe('replay')
    expect(replay).not.toContain('--records-dir')
  })

  it('passes the rules folder only when one was chosen', () => {
    const without = launched(withSettings({ journalDir: 'D:\\j' }), environment()).args
    const chosen = launched(
      withSettings({ journalDir: 'D:\\j', rulesDir: 'E:\\export' }),
      environment()
    ).args

    expect(without).not.toContain('--rules')
    expect(chosen[chosen.indexOf('--rules') + 1]).toBe('E:\\export')
  })

  it('waits for a journal folder when packaged and none is set', () => {
    expect(resolveHostLaunch(DEFAULT_SETTINGS, environment())).toEqual({
      kind: 'idle',
      reason: 'no-journal-folder'
    })
  })

  it('replays the synthetic journal when not packaged and no folder is set', () => {
    const { args } = launched(DEFAULT_SETTINGS, environment({ packaged: false }))

    expect(args.slice(0, 2)).toEqual(['replay', '--journal'])
    expect(args[2]).toBe(
      join('C:\\dev\\repo\\overlay', '..', 'tests', 'fixtures', 'journals', 'synthetic.ndjson')
    )
  })

  it('prefers a journal folder from the settings to the synthetic one', () => {
    const { args } = launched(
      withSettings({ journalDir: 'D:\\j' }),
      environment({ packaged: false })
    )

    expect(args[0]).toBe('live')
  })
})

describe('resolveHostLaunch: GHCOACH_HOST_ARGS', () => {
  it('replaces the mode and its arguments', () => {
    const { args } = launched(
      withSettings({ journalDir: 'D:\\j' }),
      environment({
        packaged: false,
        env: { GHCOACH_HOST_ARGS: 'replay --journal "C:\\a b\\j.ndjson" --instant' }
      })
    )

    expect(args.slice(0, 4)).toEqual(['replay', '--journal', 'C:\\a b\\j.ndjson', '--instant'])
    expect(args).not.toContain('D:\\j')
  })

  it('is ignored in an installed app, so an environment variable cannot change what the host does', () => {
    const result = resolveHostLaunch(
      DEFAULT_SETTINGS,
      environment({ env: { GHCOACH_HOST_ARGS: 'live --journal-dir Z:\\j' } })
    )

    expect(result).toEqual({ kind: 'idle', reason: 'no-journal-folder' })
  })

  it('keeps an option it was given instead of adding the setting for it', () => {
    const { args } = launched(
      withSettings({ rulesDir: 'E:\\from-settings' }),
      environment({
        packaged: false,
        env: {
          GHCOACH_HOST_ARGS: 'live --journal-dir Z:\\j --rules Q:\\given --sessions-dir R:\\s'
        }
      })
    )

    expect(args.filter((a) => a === '--rules')).toHaveLength(1)
    expect(args[args.indexOf('--rules') + 1]).toBe('Q:\\given')
    expect(args[args.indexOf('--sessions-dir') + 1]).toBe('R:\\s')
  })

  it('treats a blank value as not set', () => {
    expect(
      resolveHostLaunch(
        DEFAULT_SETTINGS,
        environment({ packaged: false, env: { GHCOACH_HOST_ARGS: '  ' } })
      ).kind
    ).toBe('launch') // falls back to the synthetic replay, which an unpackaged app has
    const args = launched(DEFAULT_SETTINGS, environment({ packaged: false })).args
    expect(args[0]).toBe('replay')
  })
})
