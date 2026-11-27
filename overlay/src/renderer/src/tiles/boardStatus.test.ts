import { describe, expect, it } from 'vitest'
import { INITIAL_APP_STATUS, type AppStatus } from '../../../shared/appStatus'
import { describeBoardStatus } from './boardStatus'

const running = (overrides: Partial<AppStatus> = {}): AppStatus => ({
  run: { state: 'running' },
  hostMode: 'live',
  status: {
    v: 1,
    type: 'status',
    journal: { file: 'D:\\Gloom\\journal-1.ndjson', lines: 1935, badLines: 0, lagMs: 180 },
    rules: { state: 'loaded', issues: 0 },
    error: null
  },
  ...overrides
})

describe('describeBoardStatus', () => {
  it('waits for the host before it has said anything', () => {
    expect(describeBoardStatus(null, false)).toEqual({
      text: 'Waiting for the host…',
      tone: 'ok',
      runState: 'waiting'
    })
  })

  it('names the file and the lines when all is well', () => {
    expect(describeBoardStatus(running(), false)).toEqual({
      text: 'journal-1.ndjson · 1,935 lines',
      tone: 'ok',
      runState: 'running'
    })
  })

  it('asks for the journal folder when none is chosen, as a warning', () => {
    const line = describeBoardStatus(INITIAL_APP_STATUS, false)

    expect(line.text).toContain('Choose the journal folder')
    expect(line.tone).toBe('warn')
    expect(line.runState).toBe('idle')
  })

  it('says the host is restarting, as a warning', () => {
    const line = describeBoardStatus(
      {
        ...running(),
        run: { state: 'restarting', inMs: 1000, attempt: 2, lastExit: 'exit code 1' }
      },
      false
    )

    expect(line).toMatchObject({ tone: 'warn', runState: 'restarting' })
    expect(line.text).toContain('Host restarting')
  })

  it('is calm while the host is starting, and for a finished replay', () => {
    expect(describeBoardStatus({ ...running(), run: { state: 'starting' } }, false).tone).toBe('ok')
    expect(describeBoardStatus({ ...running(), run: { state: 'finished' } }, false).tone).toBe('ok')
  })

  it('warns when the host stopped or reported an error', () => {
    expect(describeBoardStatus({ ...running(), run: { state: 'stopped' } }, false).tone).toBe(
      'warn'
    )
    const failed = running()
    if (failed.status) failed.status.error = { code: 'x', message: 'The journal folder is gone.' }
    expect(describeBoardStatus(failed, false)).toMatchObject({
      tone: 'warn',
      text: 'Host: The journal folder is gone.'
    })
  })

  it('says there is no journal yet, calmly: the game has simply not written one', () => {
    const none = running()
    if (none.status) none.status.journal = null

    expect(describeBoardStatus(none, false)).toMatchObject({ text: 'No journal yet', tone: 'ok' })
  })

  it('warns when the rules export is missing', () => {
    const missing = running()
    if (missing.status) missing.status.rules = { state: 'missing', issues: 0 }

    const line = describeBoardStatus(missing, false)

    expect(line.tone).toBe('warn')
    expect(line.text).toContain('rules export not found')
  })

  it('says the journal is quiet, as a warning, when it has been for a minute', () => {
    const line = describeBoardStatus(running(), true)

    expect(line).toMatchObject({ tone: 'warn', runState: 'running' })
    expect(line.text).toMatch(/no new journal lines/i)
  })
})
