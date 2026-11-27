import { describe, expect, it } from 'vitest'
import { appStatusSchema, describeStatus, INITIAL_APP_STATUS, type AppStatus } from './appStatus'
import type { StatusMessage } from './protocol'

function status(overrides: Partial<StatusMessage> = {}): StatusMessage {
  return {
    v: 1,
    type: 'status',
    journal: {
      file: 'D:\\game\\BepInEx\\GhCoach\\journal-1.ndjson',
      lines: 1234,
      badLines: 0,
      lagMs: 120
    },
    rules: { state: 'loaded', issues: 0 },
    error: null,
    ...overrides
  }
}

function running(overrides: Partial<AppStatus> = {}): AppStatus {
  return { run: { state: 'running' }, hostMode: 'live', status: status(), ...overrides }
}

describe('describeStatus', () => {
  it('asks for the journal folder while the host has nothing to follow', () => {
    const text = describeStatus({
      ...INITIAL_APP_STATUS,
      run: { state: 'idle', reason: 'no-journal-folder' }
    })

    expect(text).toContain('Journal folder')
  })

  it('says the host is starting', () => {
    expect(describeStatus({ ...INITIAL_APP_STATUS, run: { state: 'starting' } })).toBe(
      'Host starting…'
    )
  })

  it('says the host is restarting and why', () => {
    const text = describeStatus({
      ...INITIAL_APP_STATUS,
      run: { state: 'restarting', inMs: 2000, attempt: 2, lastExit: 'exit code 137' }
    })

    expect(text).toContain('Host restarting')
    expect(text).toContain('exit code 137')
  })

  it('says a finished replay is finished', () => {
    expect(describeStatus({ ...INITIAL_APP_STATUS, run: { state: 'finished' } })).toBe(
      'Replay finished'
    )
  })

  it('says the host is stopped', () => {
    expect(describeStatus({ ...INITIAL_APP_STATUS, run: { state: 'stopped' } })).toBe(
      'Host stopped'
    )
  })

  it('waits for the first status message from a running host', () => {
    expect(describeStatus(running({ status: null }))).toBe('Waiting for the host…')
  })

  it('shows the journal file name, line count and lag', () => {
    const text = describeStatus(running())

    expect(text).toContain('journal-1.ndjson')
    expect(text).toContain('1,234 lines')
    expect(text).not.toContain('D:\\game')
  })

  it('shows lag in seconds once it is a second or more, and leaves it out when it is small or unknown', () => {
    const lagging = status({ journal: { file: 'j.ndjson', lines: 5, badLines: 0, lagMs: 2500 } })
    const quick = status({ journal: { file: 'j.ndjson', lines: 5, badLines: 0, lagMs: 300 } })
    const unknown = status({ journal: { file: 'j.ndjson', lines: 5, badLines: 0, lagMs: null } })

    expect(describeStatus(running({ status: lagging }))).toContain('lag 3 s')
    expect(describeStatus(running({ status: quick }))).not.toContain('lag')
    expect(describeStatus(running({ status: unknown }))).not.toContain('lag')
  })

  it('leaves the lag out in a replay, where the journal times are old by design', () => {
    const replayed = status({
      journal: { file: 'j.ndjson', lines: 5, badLines: 0, lagMs: 1_795_104_273_474 }
    })

    expect(describeStatus(running({ hostMode: 'replay', status: replayed }))).toBe(
      'j.ndjson · 5 lines'
    )
  })

  it('says there is no journal yet when the host has none to follow', () => {
    expect(describeStatus(running({ status: status({ journal: null }) }))).toBe('No journal yet')
  })

  it('shows the host error message in preference to the journal', () => {
    const text = describeStatus(
      running({
        status: status({ error: { code: 'x', message: 'Cannot read the journal folder' } })
      })
    )

    expect(text).toBe('Host: Cannot read the journal folder')
  })

  it('says when the game rules are missing', () => {
    const text = describeStatus(
      running({ status: status({ rules: { state: 'missing', issues: 0 } }) })
    )

    expect(text).toContain('rules export not found')
  })
})

describe('appStatusSchema', () => {
  it('accepts the initial status and a running one', () => {
    expect(appStatusSchema.safeParse(INITIAL_APP_STATUS).success).toBe(true)
    expect(appStatusSchema.safeParse(running()).success).toBe(true)
  })

  it('accepts a restarting host', () => {
    const value = {
      ...INITIAL_APP_STATUS,
      run: { state: 'restarting', inMs: 1000, attempt: 1, lastExit: 'exit code 1' }
    }

    expect(appStatusSchema.safeParse(value).success).toBe(true)
  })

  it('rejects an unknown run state or a wrong shape', () => {
    expect(
      appStatusSchema.safeParse({ ...INITIAL_APP_STATUS, run: { state: 'exploded' } }).success
    ).toBe(false)
    expect(appStatusSchema.safeParse({ run: { state: 'running' } }).success).toBe(false)
    expect(appStatusSchema.safeParse(null).success).toBe(false)
  })
})
