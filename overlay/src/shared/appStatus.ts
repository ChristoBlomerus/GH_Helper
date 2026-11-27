import { z } from 'zod'
import { statusMessageSchema } from './protocol'

/** The host process as the overlay shows it. (The main process also knows the process id; the page never needs it.) */
export const hostRunViewSchema = z.discriminatedUnion('state', [
  z.object({ state: z.literal('idle'), reason: z.string() }),
  z.object({ state: z.literal('starting') }),
  z.object({ state: z.literal('running') }),
  z.object({
    state: z.literal('restarting'),
    inMs: z.number().int(),
    attempt: z.number().int(),
    lastExit: z.string()
  }),
  z.object({ state: z.literal('finished') }),
  z.object({ state: z.literal('stopped') })
])

export type HostRunView = z.infer<typeof hostRunViewSchema>

/** Everything the tray status line and the page's status text are made from. */
export const appStatusSchema = z.object({
  run: hostRunViewSchema,
  /** `live` or `replay`, from the host's hello message; null until the host has said hello. */
  hostMode: z.enum(['live', 'replay']).nullable(),
  /** The host's latest status message; null until it has sent one. */
  status: statusMessageSchema.nullable()
})

export type AppStatus = z.infer<typeof appStatusSchema>

export const INITIAL_APP_STATUS: AppStatus = {
  run: { state: 'idle', reason: 'not started' },
  hostMode: null,
  status: null
}

const LAG_SHOWN_FROM_MS = 1000

/** One line for the tray menu: what the overlay is following and whether it keeps up. */
export function describeStatus(app: AppStatus): string {
  switch (app.run.state) {
    case 'idle':
      return 'Choose the journal folder in the tray menu (Journal folder…)'
    case 'starting':
      return 'Host starting…'
    case 'restarting':
      return `Host restarting… (${app.run.lastExit})`
    case 'finished':
      return 'Replay finished'
    case 'stopped':
      return 'Host stopped'
    case 'running':
      return describeRunning(app.status, app.hostMode)
  }
}

function describeRunning(status: AppStatus['status'], hostMode: AppStatus['hostMode']): string {
  if (status === null) return 'Waiting for the host…'
  if (status.error !== null) return `Host: ${status.error.message}`
  if (status.journal === null) return 'No journal yet'

  const parts = [
    fileName(status.journal.file),
    `${status.journal.lines.toLocaleString('en-US')} lines`
  ]
  const lag = status.journal.lagMs
  // Lag is how far behind the game the host is; in a replay the journal's times are old by design, so it means nothing.
  if (hostMode !== 'replay' && lag !== null && lag >= LAG_SHOWN_FROM_MS)
    parts.push(`lag ${Math.round(lag / 1000)} s`)
  if (status.rules.state === 'missing') parts.push('rules export not found')
  return parts.join(' · ')
}

function fileName(path: string): string {
  const parts = path.split(/[\\/]/)
  return parts[parts.length - 1] || path
}
