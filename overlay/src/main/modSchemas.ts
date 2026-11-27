import { z } from 'zod'

/** Text from the host is shown in dialogs, so it is cut to a sensible length instead of being refused. */
const MAX_TEXT = 2000
const text = z.string().transform((value) => value.slice(0, MAX_TEXT))

/**
 * What `GhCoach.Host mod status --json` prints (the C# record `ModStatus`: camelCase names, enums by name). An unknown loader is read
 * as `Other`, which is treated as a conflict, so a newer host that knows more loaders never makes the page misjudge it.
 */
export const modStatusSchema = z.object({
  gameDirectory: text,
  gameFound: z.boolean(),
  gameRunning: z.boolean(),
  loader: z.enum(['None', 'BepInEx5', 'Other']).catch('Other'),
  loaderVersion: text.nullable(),
  conflictReason: text.nullable(),
  pluginInstalled: z.boolean(),
  pluginVersion: text.nullable(),
  bepInExAddedByGhCoach: z.boolean(),
  manifestError: text.nullish().transform((value) => value ?? null)
})
export type ModStatus = z.infer<typeof modStatusSchema>

export const SETUP_OUTCOMES = [
  'Installed',
  'Updated',
  'AlreadyInstalled',
  'Removed',
  'NotInstalled',
  'GameNotFound',
  'GameRunning',
  'Conflict',
  'AccessDenied',
  'Failed'
] as const
export type SetupOutcome = (typeof SETUP_OUTCOMES)[number]

/** What `mod install|remove --json` prints (the C# record `SetupResult`), and `mod status` when the game was not found at all. */
export const setupResultSchema = z.object({
  outcome: z.enum(SETUP_OUTCOMES),
  message: text,
  status: modStatusSchema.nullish().transform((value) => value ?? null)
})
export type SetupResult = z.infer<typeof setupResultSchema>
