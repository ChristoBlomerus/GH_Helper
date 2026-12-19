import { z } from 'zod'
import { adviceMessageSchema, planBodySchema } from './protocol'

/**
 * What the Ask tile shows (docs/phase-3-plan.md, P3-M6): the one question the player asked last, and where it is. The main process owns it
 * (the key is a global hotkey, so the page cannot start the question) and pushes the whole thing each time it changes, as it does the tiles.
 * It is not part of the host's `state`: that is a function of the journal, this is the answer to one question asked at one moment.
 */
export const askViewSchema = z.discriminatedUnion('phase', [
  /** Nothing asked yet since the overlay started. */
  z.object({ phase: z.literal('idle') }),
  /** Asked; the host is weighing the plays (a few seconds at most). */
  z.object({ phase: z.literal('asking'), id: z.number().int() }),
  /**
   * The host answered. Its `status` says whether that is advice or the reason there is none. `plan` is the party's plan that came after an
   * answer that said one would: absent while it is still being worked out, null when there turned out to be none.
   */
  z.object({
    phase: z.literal('answered'),
    message: adviceMessageSchema,
    plan: planBodySchema.nullable().optional()
  }),
  /** No answer could come: no host running, it stopped, or it never answered. */
  z.object({ phase: z.literal('failed'), reason: z.string() })
])
export type AskView = z.infer<typeof askViewSchema>

export const IDLE_ASK: AskView = { phase: 'idle' }
