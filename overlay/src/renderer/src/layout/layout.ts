import {
  MAX_DISPLAYS,
  TILE_IDS,
  type DisplayLayout,
  type LayoutFile,
  type TileId,
  type TileRect
} from '../../../shared/layout'

/** Tiles move and resize in steps of this many pixels. */
export const SNAP = 8
/** The default layout keeps this far from the display's edges. */
export const SCREEN_MARGIN = 16
/** The gap between tiles in the default layout. */
export const TILE_GAP = 16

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

export interface TileSpec {
  id: TileId
  title: string
  /** The default size, and the smallest size the tile can be given; all on the snap grid. */
  width: number
  height: number
  minWidth: number
  minHeight: number
}

/**
 * What each tile is called and how big it starts. Tuned on real data in M5 (screenshots, two characters and a summon): a tile starts
 * just big enough to show all of that without cutting a column or a row off, and its minimum is the narrowest its table can be.
 */
export const TILE_SPECS: Readonly<Record<TileId, TileSpec>> = {
  board: { id: 'board', title: 'Board', width: 360, height: 240, minWidth: 280, minHeight: 112 },
  pace: { id: 'pace', title: 'Pace', width: 512, height: 256, minWidth: 448, minHeight: 128 },
  damage: { id: 'damage', title: 'Damage', width: 448, height: 288, minWidth: 384, minHeight: 128 },
  // 552 px shows every column with a party of four and its summons (measured on the saved journals, 2026-11-25); the rest is room for
  // bigger figures later in a long scenario.
  support: {
    id: 'support',
    title: 'Support',
    width: 560,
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
  ask: { id: 'ask', title: 'What next?', width: 480, height: 400, minWidth: 384, minHeight: 160 }
}

const snap = (value: number): number => Math.round(value / SNAP) * SNAP
const snapDown = (value: number): number => Math.floor(value / SNAP) * SNAP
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

/** The planned default: a column at the right edge, in the tile order; when a column is full, the next one starts to its left. */
export function defaultLayout(display: Size): DisplayLayout {
  const bottom = snapDown(display.height - SCREEN_MARGIN)
  let columnRight = snapDown(display.width - SCREEN_MARGIN)
  let columnWidth = 0
  let y = SCREEN_MARGIN
  let columnHasTiles = false

  const tiles: TileRect[] = TILE_IDS.map((id) => {
    const spec = TILE_SPECS[id]
    if (columnHasTiles && y + spec.height > bottom) {
      columnRight -= columnWidth + TILE_GAP
      columnWidth = 0
      y = SCREEN_MARGIN
      columnHasTiles = false
    }
    const placed = fit(
      { x: columnRight - spec.width, y, w: spec.width, h: spec.height },
      spec,
      display
    )
    y += placed.h + TILE_GAP
    columnWidth = Math.max(columnWidth, placed.w)
    columnHasTiles = true
    return { id, ...placed }
  })
  return { tiles, hidden: [] }
}

/**
 * Makes any saved layout safe to show: every tile present once (a missing one at its default place), on the grid, at least its
 * minimum size and on the display. With nothing saved it is the default layout.
 */
export function normalizeLayout(saved: DisplayLayout | undefined, display: Size): DisplayLayout {
  const defaults = defaultLayout(display)
  if (saved === undefined) return defaults
  const tiles = TILE_IDS.map((id): TileRect => {
    const found = saved.tiles.find((tile) => tile.id === id)
    if (found === undefined) return defaults.tiles.find((tile) => tile.id === id) as TileRect
    return { id, ...fit(found, TILE_SPECS[id], display) }
  })
  return { tiles, hidden: [...new Set(saved.hidden)] }
}

/** Moves and/or resizes one tile. The result is snapped, at least the minimum size and on the display. */
export function setTileRect(
  layout: DisplayLayout,
  id: TileId,
  rect: Rect,
  display: Size
): DisplayLayout {
  if (!layout.tiles.some((tile) => tile.id === id)) return layout
  return {
    ...layout,
    tiles: layout.tiles.map((tile) =>
      tile.id === id ? { id, ...fit(rect, TILE_SPECS[id], display) } : tile
    )
  }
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
      tile.id === id ? { id, ...fit(tile, TILE_SPECS[id], display) } : tile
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
