import { z } from 'zod'

/** The tiles, in the order of the default layout (docs/phase-1-plan.md §4.2). */
export const TILE_IDS = [
  'board',
  'pace',
  'damage',
  'support',
  'deck',
  'threat',
  'win',
  'cards',
  'ask',
  'review',
  'goal',
  'moments',
  'records',
  'team'
] as const
export type TileId = (typeof TILE_IDS)[number]

/** A layout is kept per display size, so this many different ones are remembered; more would only be a damaged or hostile file. */
export const MAX_DISPLAYS = 16
const MAX_KEY_LENGTH = 64
const LIMIT = 100_000

const tileId = z.enum(TILE_IDS)
const coordinate = z.number().int().min(-LIMIT).max(LIMIT)
const length = z.number().int().min(1).max(LIMIT)

/** Whether a tile's height follows what it shows (`content`) or is the one the user gave it (`fixed`). */
export const FIT_MODES = ['content', 'fixed'] as const
export type FitMode = (typeof FIT_MODES)[number]

/** Whether a tile flows in the default columns (`auto`) or stays where the user put it (`user`). */
export const PLACEMENTS = ['auto', 'user'] as const
export type Placement = (typeof PLACEMENTS)[number]

/**
 * A tile's place. `fit` and `placed` are what the user has changed (docs/phase-4-plan.md §4b); a tile saved before they existed has
 * neither, and the page works them out from how it differs from the old defaults.
 */
export const tileRectSchema = z.object({
  id: tileId,
  x: coordinate,
  y: coordinate,
  w: length,
  h: length,
  fit: z.enum(FIT_MODES).optional(),
  placed: z.enum(PLACEMENTS).optional()
})
export type TileRect = z.infer<typeof tileRectSchema>

// One entry per tile at most; more could only come from a damaged or hostile file.
const displayLayoutSchema = z.object({
  tiles: z.array(tileRectSchema).max(TILE_IDS.length),
  hidden: z.array(tileId).max(TILE_IDS.length)
})

/** One display's layout: where each tile is (hidden tiles keep their last place) and which tiles are hidden. */
export type DisplayLayout = z.infer<typeof displayLayoutSchema>

/** `layout.json` (docs/phase-1-plan.md §3.3): a layout per display key. This strict form is what the page may send to be saved. */
export const layoutFileSchema = z.object({
  v: z.literal(1),
  displays: z
    .record(z.string().min(1).max(MAX_KEY_LENGTH), displayLayoutSchema)
    .refine((displays) => Object.keys(displays).length <= MAX_DISPLAYS, 'too many displays')
})
export type LayoutFile = z.infer<typeof layoutFileSchema>

export const EMPTY_LAYOUT_FILE: LayoutFile = { v: 1, displays: {} }

/** Which display the overlay covers, as the page needs it: the key its layout is saved under, and the size to lay tiles out in. */
export const displayInfoSchema = z.object({
  key: z.string().min(1).max(MAX_KEY_LENGTH),
  width: z.number().int().min(1).max(LIMIT),
  height: z.number().int().min(1).max(LIMIT)
})
export type DisplayInfo = z.infer<typeof displayInfoSchema>

/** What the tray can ask the page to do to its layout. */
export const layoutCommandSchema = z.literal('reset-layout')
export type LayoutCommand = z.infer<typeof layoutCommandSchema>

/** `2560x1440@1.25`: a layout belongs to a display size and scale, so a different monitor gets its own. */
export function displayKey(width: number, height: number, scaleFactor: number): string {
  return `${width}x${height}@${Number(scaleFactor.toFixed(2))}`
}

export interface ParsedLayoutFile {
  file: LayoutFile
  /** The text wasn't a version-1 layout object, so the file was replaced by an empty one. */
  corrupt: boolean
}

/**
 * Reads `layout.json`. A damaged display (or tile) is dropped on its own, so one bad entry never loses the rest;
 * only text that isn't a version-1 layout object at all counts as corrupt.
 */
export function parseLayoutFile(text: string): ParsedLayoutFile {
  let value: unknown
  try {
    value = JSON.parse(text)
  } catch {
    return { file: EMPTY_LAYOUT_FILE, corrupt: true }
  }
  if (typeof value !== 'object' || value === null || (value as { v?: unknown }).v !== 1) {
    return { file: EMPTY_LAYOUT_FILE, corrupt: true }
  }
  const raw = (value as { displays?: unknown }).displays
  const entries =
    typeof raw === 'object' && raw !== null && !Array.isArray(raw) ? Object.entries(raw) : []

  const displays: [string, DisplayLayout][] = []
  for (const [key, display] of entries) {
    if (displays.length >= MAX_DISPLAYS) break
    if (key === '__proto__' || key.length === 0 || key.length > MAX_KEY_LENGTH) continue
    const parsed = parseDisplay(display)
    if (parsed !== null) displays.push([key, parsed])
  }
  return { file: { v: 1, displays: Object.fromEntries(displays) }, corrupt: false }
}

function parseDisplay(value: unknown): DisplayLayout | null {
  if (typeof value !== 'object' || value === null) return null
  const { tiles, hidden } = value as { tiles?: unknown; hidden?: unknown }
  if (!Array.isArray(tiles) || !Array.isArray(hidden)) return null
  return {
    tiles: tiles.slice(0, TILE_IDS.length).flatMap((tile) => {
      const parsed = tileRectSchema.safeParse(tile)
      return parsed.success ? [parsed.data] : []
    }),
    hidden: hidden.slice(0, TILE_IDS.length).flatMap((id) => {
      const parsed = tileId.safeParse(id)
      return parsed.success ? [parsed.data] : []
    })
  }
}
