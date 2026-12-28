import {
  MAX_DISPLAYS,
  TILE_IDS,
  type DisplayLayout,
  type FitMode,
  type LayoutFile,
  type Placement,
  type TileId,
  type TileRect
} from '../../../shared/layout'

/** Tiles move and resize in steps of this many pixels. */
export const SNAP = 8
/** The default layout keeps this far from the display's edges. */
export const SCREEN_MARGIN = 16
/** The gap between tiles in the default layout. */
export const TILE_GAP = 16
/**
 * The room a tile keeps for its title: the line inside it in view mode, and the title bar that edit mode puts there instead. A tile is
 * measured without its title and this is added, so it is as tall in view mode as in edit mode and nothing moves when the mode changes
 * (docs/phase-4-plan.md §4b decision 7).
 */
export const HEADER_ALLOWANCE = 40
/** What surrounds a tile's content: the body's padding (10 above and below) and the panel's border (1 each side). */
export const FRAME_CHROME = 22

export interface Size {
  width: number
  height: number
}

export interface Rect {
  x: number
  y: number
  w: number
  h: number
}

/** What the user changed when a tile's rectangle changed: it was moved (`placed`), or its height was given (`fit`). */
export interface TilePatch {
  placed?: Placement
  fit?: FitMode
}

export interface TileSpec {
  id: TileId
  title: string
  /** The default width, and the height a tile has until its content has been measured; all on the snap grid. */
  width: number
  height: number
  minWidth: number
  minHeight: number
}

/**
 * What each tile is called and how wide it starts. Widths show every column with a party of four and its summons; a tile's height follows
 * its content (docs/phase-4-plan.md §4b), so `height` is only where it starts before the content has been measured.
 */
export const TILE_SPECS: Readonly<Record<TileId, TileSpec>> = {
  board: { id: 'board', title: 'Board', width: 360, height: 240, minWidth: 280, minHeight: 112 },
  pace: { id: 'pace', title: 'Pace', width: 512, height: 256, minWidth: 448, minHeight: 128 },
  // 528 px: eight rows (a party of four and four summons) need 517 px for every column (tileFit.spec.ts, 2026-12-18).
  damage: { id: 'damage', title: 'Damage', width: 528, height: 288, minWidth: 384, minHeight: 128 },
  // 608 px shows every column with a party of four and its summons: the content is 599 px with the Recover column (tileFit.spec.ts,
  // 2026-12-19; 552 px before it, measured on the saved journals 2026-11-25); the rest is room for bigger figures later in a long scenario.
  support: {
    id: 'support',
    title: 'Support',
    width: 608,
    height: 232,
    minWidth: 376,
    minHeight: 120
  },
  deck: { id: 'deck', title: 'Deck', width: 416, height: 320, minWidth: 336, minHeight: 136 },
  threat: {
    id: 'threat',
    title: 'Threat',
    width: 448,
    height: 288,
    minWidth: 376,
    minHeight: 128
  },
  win: { id: 'win', title: 'Win chance', width: 384, height: 312, minWidth: 304, minHeight: 112 },
  cards: { id: 'cards', title: 'Cards', width: 464, height: 232, minWidth: 368, minHeight: 112 },
  // Three plays for one character with the best play's steps and a note or two; with several characters, the best play of each.
  ask: { id: 'ask', title: 'What next?', width: 480, height: 400, minWidth: 384, minHeight: 160 },
  // The advice and what was played side by side, two compact cards across each: 640 px for a round of two characters (docs/phase-4-plan.md §4f).
  review: { id: 'review', title: 'Review', width: 640, height: 280, minWidth: 448, minHeight: 112 },
  // A group of up to five columns for a party of four, with a note under its title (docs/phase-4-review-plan.md §4j).
  goal: { id: 'goal', title: 'Goal', width: 480, height: 240, minWidth: 352, minHeight: 112 },
  // The latest moment and the three biggest, a sentence each with its size (docs/phase-4-review-plan.md §4k).
  moments: {
    id: 'moments',
    title: 'Key moments',
    width: 480,
    height: 224,
    minWidth: 352,
    minHeight: 112
  },
  // The new records of this scenario, a line each (docs/phase-4-review-plan.md §4l); the full view tables every stat of every character.
  records: {
    id: 'records',
    title: 'Records',
    width: 416,
    height: 176,
    minWidth: 320,
    minHeight: 112
  },
  // Who did what for the others, and what the journal shows one may have left another unable to do (docs/phase-4-play-plan.md §4p). Hidden by
  // default like the other Phase 4 tiles, so it is shown from the edit bar when it is wanted.
  team: {
    id: 'team',
    title: 'Team synergy',
    width: 512,
    height: 240,
    minWidth: 384,
    minHeight: 112
  }
}

/**
 * Tiles that start hidden: the other nine fill three columns of a 1080p screen, so a tenth would cover or push out one the user reads
 * during play. The review is read between rounds (docs/phase-4-plan.md §4f), and the goal's figures are about one scenario's objective
 * (docs/phase-4-review-plan.md §4j), and the key moments are looked back on (§4k), and the records are for the end of a scenario (§4l; the
 * stars in the Damage and Support tiles say the same while it is played). A layout saved before the tile existed starts it hidden
 * too, so a tile the user arranged is not covered by one it did not ask for. They are shown from the edit bar, or from the toolbar's pages.
 */
const HIDDEN_BY_DEFAULT: readonly TileId[] = ['review', 'goal', 'moments', 'records', 'team']

/**
 * The widths a tile started at before today's: a saved tile of exactly one of them still has the width it was given, and takes today's.
 * (Its figures would otherwise be cut off at the right, which nothing on the screen would say.) A user's own width is never one of these.
 */
const PREVIOUS_DEFAULT_WIDTHS: Readonly<Partial<Record<TileId, readonly number[]>>> = {
  support: [560]
}

/** The sizes tiles had before they followed their content: a saved tile of exactly this size was never resized by its user. */
const LEGACY_SIZES: Readonly<Record<TileId, { w: number; h: number }>> = {
  board: { w: 360, h: 240 },
  pace: { w: 512, h: 256 },
  damage: { w: 448, h: 288 },
  support: { w: 560, h: 232 },
  deck: { w: 416, h: 320 },
  threat: { w: 448, h: 288 },
  win: { w: 384, h: 312 },
  cards: { w: 464, h: 232 },
  ask: { w: 480, h: 400 },
  review: { w: 640, h: 280 },
  goal: { w: 480, h: 240 },
  moments: { w: 480, h: 224 },
  records: { w: 416, h: 176 },
  team: { w: 512, h: 240 }
}

const snap = (value: number): number => Math.round(value / SNAP) * SNAP
const snapDown = (value: number): number => Math.floor(value / SNAP) * SNAP
const snapUp = (value: number): number => Math.ceil(value / SNAP) * SNAP
const between = (value: number, low: number, high: number): number =>
  Math.min(Math.max(value, low), high)

/** Snaps a rectangle to the grid, gives it at least the tile's minimum size, and keeps it inside the display. */
function fit(rect: Rect, spec: TileSpec, display: Size): Rect {
  const maxW = snapDown(display.width)
  const maxH = snapDown(display.height)
  const w = between(snap(rect.w), Math.min(spec.minWidth, maxW), maxW)
  const h = between(snap(rect.h), Math.min(spec.minHeight, maxH), maxH)
  return {
    x: between(snap(rect.x), 0, snapDown(display.width - w)),
    y: between(snap(rect.y), 0, snapDown(display.height - h)),
    w,
    h
  }
}

/** What a tile's height is, given the height its content measured at: the content, its frame and the title bar's room, on the grid. */
export function tileHeightFor(contentHeight: number): number {
  return snapUp(contentHeight + FRAME_CHROME + HEADER_ALLOWANCE)
}

interface FlowItem {
  id: TileId
  w: number
  h: number
}

/**
 * Lays tiles out in columns from the right edge, in the order given: a tile goes under the one before it, and starts the next column to
 * the left when it would pass the bottom of the display.
 */
function flow(display: Size, items: readonly FlowItem[]): Map<TileId, Rect> {
  const bottom = snapDown(display.height - SCREEN_MARGIN)
  let columnRight = snapDown(display.width - SCREEN_MARGIN)
  let columnWidth = 0
  let y = SCREEN_MARGIN
  const placedTiles = new Map<TileId, Rect>()

  for (const item of items) {
    // Below the top margin means the column already has a tile in it.
    if (y > SCREEN_MARGIN && y + item.h > bottom) {
      columnRight -= columnWidth + TILE_GAP
      columnWidth = 0
      y = SCREEN_MARGIN
    }
    const placed = fit(
      { x: columnRight - item.w, y, w: item.w, h: item.h },
      TILE_SPECS[item.id],
      display
    )
    y += placed.h + TILE_GAP
    columnWidth = Math.max(columnWidth, placed.w)
    placedTiles.set(item.id, placed)
  }
  return placedTiles
}

/** Every tile of the default layout in its place: following its content, flowing in the columns. */
export function defaultLayout(display: Size): DisplayLayout {
  const placed = flow(
    display,
    TILE_IDS.filter((id) => !HIDDEN_BY_DEFAULT.includes(id)).map((id) => ({
      id,
      w: TILE_SPECS[id].width,
      h: TILE_SPECS[id].height
    }))
  )
  const tiles: TileRect[] = TILE_IDS.map((id) => ({
    id,
    // A tile that starts hidden flows with the others when it is shown, so where it is until then does not matter.
    ...(placed.get(id) ??
      fit(
        { x: SCREEN_MARGIN, y: SCREEN_MARGIN, w: TILE_SPECS[id].width, h: TILE_SPECS[id].height },
        TILE_SPECS[id],
        display
      )),
    fit: 'content',
    placed: 'auto'
  }))
  return { tiles, hidden: [...HIDDEN_BY_DEFAULT] }
}

/** Where the tiles started on this display before they followed their content, to tell a tile its user never touched. */
function legacyDefaults(display: Size): Map<TileId, Rect> {
  return flow(
    display,
    TILE_IDS.map((id) => ({ id, w: LEGACY_SIZES[id].w, h: LEGACY_SIZES[id].h }))
  )
}

/**
 * A tile saved before `fit` and `placed` existed: it follows its content if it is the size it started at, and flows with the others if
 * it is where it started. Anything else is the user's, and stays as saved.
 */
function migrated(tile: TileRect, legacy: Rect | undefined, spec: TileSpec): TileRect {
  const sameSize = legacy !== undefined && tile.w === legacy.w && tile.h === legacy.h
  const samePlace = legacy !== undefined && tile.x === legacy.x && tile.y === legacy.y
  const fitMode: FitMode = tile.fit ?? (sameSize ? 'content' : 'fixed')
  const placement: Placement = tile.placed ?? (samePlace ? 'auto' : 'user')
  // A tile the user never resized takes today's default width, which may be a different one.
  const width = tile.fit === undefined && sameSize ? spec.width : tile.w
  return { ...tile, w: width, fit: fitMode, placed: placement }
}

/**
 * Makes any saved layout safe to show: every tile present once (a missing one at its default place), on the grid, at least its
 * minimum size and on the display. With nothing saved it is the default layout.
 */
export function normalizeLayout(saved: DisplayLayout | undefined, display: Size): DisplayLayout {
  const defaults = defaultLayout(display)
  if (saved === undefined) return defaults
  const legacy = legacyDefaults(display)
  const tiles = TILE_IDS.map((id): TileRect => {
    const found = saved.tiles.find((tile) => tile.id === id)
    if (found === undefined) return defaults.tiles.find((tile) => tile.id === id) as TileRect
    const spec = TILE_SPECS[id]
    const known =
      found.fit === undefined || found.placed === undefined
        ? migrated(found, legacy.get(id), spec)
        : found
    const width = PREVIOUS_DEFAULT_WIDTHS[id]?.includes(known.w) === true ? spec.width : known.w
    return {
      id,
      ...fit({ ...known, w: width }, spec, display),
      fit: known.fit,
      placed: known.placed
    }
  })
  const unseen = HIDDEN_BY_DEFAULT.filter((id) => !saved.tiles.some((tile) => tile.id === id))
  return { tiles, hidden: [...new Set([...saved.hidden, ...unseen])] }
}

/**
 * The layout as it is drawn: each tile that follows its content is as tall as its content measured at (never past the display), and
 * the tiles that flow are laid out again in the columns with those heights. Tiles the user placed stay where they are.
 */
export function effectiveLayout(
  layout: DisplayLayout,
  heights: Readonly<Partial<Record<TileId, number>>>,
  display: Size
): DisplayLayout {
  const tallest = snapDown(display.height - 2 * SCREEN_MARGIN)
  const sized = layout.tiles.map((tile): TileRect => {
    const measured = heights[tile.id]
    if (tile.fit === 'fixed' || measured === undefined) return tile
    const spec = TILE_SPECS[tile.id]
    return {
      ...tile,
      h: between(snapUp(measured), spec.minHeight, Math.max(spec.minHeight, tallest))
    }
  })
  const flowing = sized.filter((tile) => tile.placed !== 'user' && !layout.hidden.includes(tile.id))
  const places = flow(display, flowing)
  return {
    ...layout,
    tiles: sized.map((tile) => {
      const place = places.get(tile.id)
      return { ...tile, ...(place ?? fit(tile, TILE_SPECS[tile.id], display)) }
    })
  }
}

/** Moves and/or resizes one tile. The result is snapped, at least the minimum size and on the display. */
export function setTileRect(
  layout: DisplayLayout,
  id: TileId,
  rect: Rect,
  display: Size,
  patch: TilePatch = {}
): DisplayLayout {
  if (!layout.tiles.some((tile) => tile.id === id)) return layout
  return {
    ...layout,
    tiles: layout.tiles.map((tile) =>
      tile.id === id
        ? {
            id,
            ...fit(rect, TILE_SPECS[id], display),
            fit: patch.fit ?? tile.fit ?? 'content',
            placed: patch.placed ?? tile.placed ?? 'auto'
          }
        : tile
    )
  }
}

/** Gives a tile back its default width and a height that follows its content, and has it flow with the others again. */
export function fitTile(layout: DisplayLayout, id: TileId, display: Size): DisplayLayout {
  const spec = TILE_SPECS[id]
  return setTileRect(
    layout,
    id,
    { ...(layout.tiles.find((tile) => tile.id === id) as TileRect), w: spec.width, h: spec.height },
    display,
    { fit: 'content', placed: 'auto' }
  )
}

/** Hides a tile; it keeps its place for when it is shown again. */
export function hideTile(layout: DisplayLayout, id: TileId): DisplayLayout {
  if (layout.hidden.includes(id)) return layout
  return { ...layout, hidden: [...layout.hidden, id] }
}

/** Shows a hidden tile where it was, moved back onto the display if the display got smaller meanwhile. */
export function showTile(layout: DisplayLayout, id: TileId, display: Size): DisplayLayout {
  if (!layout.hidden.includes(id)) return layout
  return {
    hidden: layout.hidden.filter((hiddenId) => hiddenId !== id),
    tiles: layout.tiles.map((tile) =>
      tile.id === id ? { ...tile, ...fit(tile, TILE_SPECS[id], display) } : tile
    )
  }
}

/** The saved layouts with one display's layout stored (or replaced). A new display past the limit pushes out the oldest one. */
export function withDisplay(file: LayoutFile, key: string, layout: DisplayLayout): LayoutFile {
  const others = Object.entries(file.displays).filter(([existing]) => existing !== key)
  const kept = others.slice(Math.max(0, others.length + 1 - MAX_DISPLAYS))
  return { v: 1, displays: Object.fromEntries([...kept, [key, layout]]) }
}

export function visibleTiles(layout: DisplayLayout): TileRect[] {
  return layout.tiles.filter((tile) => !layout.hidden.includes(tile.id))
}

export function hiddenTileIds(layout: DisplayLayout): TileId[] {
  return layout.hidden
}
