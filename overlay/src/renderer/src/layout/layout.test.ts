import { describe, expect, it } from 'vitest'
import {
  MAX_DISPLAYS,
  TILE_IDS,
  type DisplayLayout,
  type LayoutFile,
  type TileRect
} from '../../../shared/layout'
import {
  HEADER_ALLOWANCE,
  SCREEN_MARGIN,
  SNAP,
  TILE_GAP,
  TILE_SPECS,
  defaultLayout,
  effectiveLayout,
  fitTile,
  hiddenTileIds,
  hideTile,
  normalizeLayout,
  setTileRect,
  showTile,
  tileHeightFor,
  visibleTiles,
  withDisplay
} from './layout'

const DISPLAYS = [
  { width: 2560, height: 1440 },
  { width: 1920, height: 1080 },
  { width: 1366, height: 768 },
  { width: 1280, height: 720 }
]
const BIG = DISPLAYS[0]

function rectOf(layout: DisplayLayout, id: TileRect['id']): TileRect {
  const rect = layout.tiles.find((tile) => tile.id === id)
  if (rect === undefined) throw new Error(`no tile ${id}`)
  return rect
}

function overlap(a: TileRect, b: TileRect): boolean {
  return a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h
}

describe('tile specs', () => {
  it('has one for every tile, with sizes on the snap grid and defaults at least the minimum', () => {
    for (const id of TILE_IDS) {
      const spec = TILE_SPECS[id]
      expect(spec.id).toBe(id)
      for (const value of [spec.width, spec.height, spec.minWidth, spec.minHeight]) {
        expect(value % SNAP).toBe(0)
      }
      expect(spec.width).toBeGreaterThanOrEqual(spec.minWidth)
      expect(spec.height).toBeGreaterThanOrEqual(spec.minHeight)
    }
  })
})

describe('defaultLayout', () => {
  it('stacks the tiles in a column at the right edge with 16 px margins, in the planned order, and starts a second column when the first is full', () => {
    const layout = defaultLayout(BIG)

    expect(layout.tiles.map((tile) => tile.id)).toEqual([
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
    ])
    // The review is read between rounds, the goal's figures are about one objective, the moments are looked back on, the records are for the end
    // of a scenario, and a tenth tile does not fit a 1080p screen: all four start hidden (docs/phase-4-plan.md §4f, docs/phase-4-review-plan.md §4j, §4k and §4l).
    expect(layout.hidden).toEqual(['review', 'goal', 'moments', 'records', 'team'])
    const firstColumn = layout.tiles.slice(0, 5)
    let expectedY = SCREEN_MARGIN
    for (const tile of firstColumn) {
      expect(tile.x + tile.w).toBe(BIG.width - SCREEN_MARGIN)
      expect(tile.y).toBe(expectedY)
      expectedY += tile.h + TILE_GAP
    }
    const columnLeft = Math.min(...firstColumn.map((tile) => tile.x))
    const threat = rectOf(layout, 'threat')
    expect(threat.y).toBe(SCREEN_MARGIN)
    expect(threat.x + threat.w).toBe(columnLeft - TILE_GAP)
    const win = rectOf(layout, 'win')
    expect(win.x + win.w).toBe(threat.x + threat.w)
    expect(win.y).toBe(threat.y + threat.h + TILE_GAP)
    const cards = rectOf(layout, 'cards')
    expect(cards.x + cards.w).toBe(win.x + win.w)
    expect(cards.y).toBe(win.y + win.h + TILE_GAP)
  })

  it.each(DISPLAYS)('keeps every tile on a $width x $height display, on the grid', (display) => {
    const layout = defaultLayout(display)

    for (const tile of layout.tiles) {
      expect(tile.x).toBeGreaterThanOrEqual(0)
      expect(tile.y).toBeGreaterThanOrEqual(0)
      expect(tile.x + tile.w).toBeLessThanOrEqual(display.width)
      expect(tile.y + tile.h).toBeLessThanOrEqual(display.height)
      for (const value of [tile.x, tile.y, tile.w, tile.h]) expect(value % SNAP).toBe(0)
    }
  })

  // The tiles are sized to show real data without cutting anything off, which takes three columns' worth of width on a 720p screen:
  // there the defaults may overlap, and the user moves or hides a tile in edit mode.
  it.each(DISPLAYS.filter((display) => display.height >= 1080))(
    'starts with no tile overlapping another on a $width x $height display',
    (display) => {
      const shown = visibleTiles(defaultLayout(display))

      for (const a of shown) {
        for (const b of shown) if (a.id !== b.id) expect(overlap(a, b)).toBe(false)
      }
    }
  )

  it('starts a second column to the left when the first is full', () => {
    const layout = defaultLayout({ width: 1366, height: 600 })

    const xs = new Set(layout.tiles.map((tile) => tile.x))
    expect(xs.size).toBeGreaterThan(1)
  })
})

describe('setTileRect', () => {
  const start = defaultLayout(BIG)

  it('moves and resizes one tile and leaves the others as they were', () => {
    const next = setTileRect(start, 'damage', { x: 400, y: 200, w: 400, h: 240 }, BIG)

    expect(rectOf(next, 'damage')).toEqual({
      id: 'damage',
      x: 400,
      y: 200,
      w: 400,
      h: 240,
      fit: 'content',
      placed: 'auto'
    })
    for (const id of ['board', 'pace', 'support', 'deck'] as const) {
      expect(rectOf(next, id)).toEqual(rectOf(start, id))
    }
  })

  it('does not change the layout it was given', () => {
    const before = JSON.stringify(start)

    setTileRect(start, 'board', { x: 8, y: 8, w: 400, h: 200 }, BIG)

    expect(JSON.stringify(start)).toBe(before)
  })

  it('snaps to the 8 px grid', () => {
    const next = setTileRect(start, 'board', { x: 203, y: 197, w: 333, h: 131 }, BIG)

    expect(rectOf(next, 'board')).toMatchObject({ id: 'board', x: 200, y: 200, w: 336, h: 128 })
  })

  it('does not let a tile get smaller than its minimum', () => {
    const next = setTileRect(start, 'deck', { x: 100, y: 100, w: 8, h: 8 }, BIG)

    const spec = TILE_SPECS.deck
    expect(rectOf(next, 'deck')).toMatchObject({ w: spec.minWidth, h: spec.minHeight })
  })

  it('keeps a tile on the screen, moving it back rather than shrinking it when it fits', () => {
    const next = setTileRect(start, 'board', { x: 5000, y: -300, w: 336, h: 128 }, BIG)

    expect(rectOf(next, 'board')).toMatchObject({
      id: 'board',
      x: BIG.width - 336,
      y: 0,
      w: 336,
      h: 128
    })
  })

  it('records what the user changed: a moved tile is theirs to place, a tile given a height keeps it', () => {
    const moved = setTileRect(start, 'board', { x: 40, y: 40, w: 360, h: 240 }, BIG, {
      placed: 'user'
    })
    const resized = setTileRect(start, 'board', { x: 2184, y: 16, w: 360, h: 400 }, BIG, {
      fit: 'fixed'
    })

    expect(rectOf(moved, 'board')).toMatchObject({ fit: 'content', placed: 'user' })
    expect(rectOf(resized, 'board')).toMatchObject({ fit: 'fixed', placed: 'auto' })
  })

  it('shrinks a tile that is larger than the screen', () => {
    const small = { width: 400, height: 300 }

    const next = setTileRect(defaultLayout(small), 'deck', { x: 0, y: 0, w: 2000, h: 2000 }, small)

    expect(rectOf(next, 'deck')).toMatchObject({ x: 0, y: 0, w: 400, h: 296 })
  })

  it('ignores a tile that is not in the layout', () => {
    const without: DisplayLayout = {
      tiles: start.tiles.filter((tile) => tile.id !== 'deck'),
      hidden: []
    }

    expect(setTileRect(without, 'deck', { x: 0, y: 0, w: 400, h: 200 }, BIG)).toEqual(without)
  })
})

describe('hideTile and showTile', () => {
  it('hides a tile but remembers where it was, and shows it there again', () => {
    const start = setTileRect(
      defaultLayout(BIG),
      'support',
      { x: 640, y: 320, w: 336, h: 176 },
      BIG
    )

    const hidden = hideTile(start, 'support')
    expect(hidden.hidden).toEqual(['review', 'goal', 'moments', 'records', 'team', 'support'])
    expect(visibleTiles(hidden).map((tile) => tile.id)).not.toContain('support')
    expect(hiddenTileIds(hidden)).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team',
      'support'
    ])

    const shown = showTile(hidden, 'support', BIG)
    expect(shown.hidden).toEqual(['review', 'goal', 'moments', 'records', 'team'])
    expect(rectOf(shown, 'support')).toEqual(rectOf(start, 'support'))
  })

  it('does not list a tile twice when it is hidden twice, and ignores showing one that is not hidden', () => {
    const once = hideTile(defaultLayout(BIG), 'deck')

    expect(hideTile(once, 'deck').hidden).toEqual([
      'review',
      'goal',
      'moments',
      'records',
      'team',
      'deck'
    ])
    expect(showTile(defaultLayout(BIG), 'deck', BIG)).toEqual(defaultLayout(BIG))
  })

  it('puts a tile back on the screen if the display got smaller while it was hidden', () => {
    const wide = hideTile(
      setTileRect(defaultLayout(BIG), 'board', { x: 2000, y: 1000, w: 336, h: 128 }, BIG),
      'board'
    )
    const small = { width: 800, height: 600 }

    const shown = showTile(wide, 'board', small)

    const rect = rectOf(shown, 'board')
    expect(rect.x + rect.w).toBeLessThanOrEqual(small.width)
    expect(rect.y + rect.h).toBeLessThanOrEqual(small.height)
  })

  it('does not change the layout it was given', () => {
    const start = defaultLayout(BIG)
    const before = JSON.stringify(start)

    hideTile(start, 'board')

    expect(JSON.stringify(start)).toBe(before)
  })
})

describe('withDisplay', () => {
  it('stores a display layout under its key and keeps the other displays', () => {
    const other = defaultLayout(DISPLAYS[1])
    const file: LayoutFile = { v: 1, displays: { a: other } }
    const mine = hideTile(defaultLayout(BIG), 'deck')

    const next = withDisplay(file, 'b', mine)

    expect(next.displays).toEqual({ a: other, b: mine })
    expect(file.displays).toEqual({ a: other })
  })

  it('replaces the layout already stored under that key', () => {
    const file: LayoutFile = { v: 1, displays: { a: defaultLayout(BIG) } }
    const changed = hideTile(defaultLayout(BIG), 'board')

    expect(withDisplay(file, 'a', changed).displays).toEqual({ a: changed })
  })

  it('forgets the oldest display when a new one would pass the limit', () => {
    const displays = Object.fromEntries(
      Array.from({ length: MAX_DISPLAYS }, (_, index) => [`d${index}`, defaultLayout(BIG)])
    )

    const next = withDisplay({ v: 1, displays }, 'new', defaultLayout(BIG))

    const keys = Object.keys(next.displays)
    expect(keys).toHaveLength(MAX_DISPLAYS)
    expect(keys).not.toContain('d0')
    expect(keys[keys.length - 1]).toBe('new')
  })
})

describe('normalizeLayout', () => {
  it('gives the default layout when there is none saved', () => {
    expect(normalizeLayout(undefined, BIG)).toEqual(defaultLayout(BIG))
  })

  it('keeps a good saved layout as it is', () => {
    const saved = hideTile(
      setTileRect(defaultLayout(BIG), 'pace', { x: 800, y: 400, w: 360, h: 200 }, BIG),
      'deck'
    )

    expect(normalizeLayout(saved, BIG)).toEqual(saved)
  })

  it('adds a tile the saved layout lacks (an older version) at its default place', () => {
    const saved: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'deck'),
      hidden: []
    }

    const result = normalizeLayout(saved, BIG)

    expect(result.tiles.map((tile) => tile.id).sort()).toEqual([...TILE_IDS].sort())
    expect(rectOf(result, 'deck')).toEqual(rectOf(defaultLayout(BIG), 'deck'))
  })

  it('starts the review hidden in a layout saved before it existed, and keeps what the user chose once it is saved', () => {
    const old: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'review'),
      hidden: ['deck']
    }

    const result = normalizeLayout(old, BIG)

    expect(result.hidden).toEqual(['deck', 'review'])
    expect(rectOf(result, 'review')).toBeDefined()

    const shown = showTile(result, 'review', BIG)
    expect(shown.hidden).toEqual(['deck'])
    expect(normalizeLayout(shown, BIG).hidden).toEqual(['deck'])
  })

  it('starts the goal hidden in a layout saved before it existed, and leaves the other tiles as the user had them', () => {
    const old: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'goal'),
      hidden: ['deck', 'review', 'moments']
    }

    const result = normalizeLayout(old, BIG)

    expect(result.hidden).toEqual(['deck', 'review', 'moments', 'goal'])
    expect(rectOf(result, 'goal')).toBeDefined()
    expect(normalizeLayout(showTile(result, 'goal', BIG), BIG).hidden).toEqual([
      'deck',
      'review',
      'moments'
    ])
  })

  it('starts the key moments hidden in a layout saved before they existed', () => {
    const old: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'moments'),
      hidden: ['review', 'goal']
    }

    expect(normalizeLayout(old, BIG).hidden).toEqual(['review', 'goal', 'moments'])
  })

  it('starts the team tile hidden in a layout saved before it existed, with the user’s other tiles as they were', () => {
    const old: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'team'),
      hidden: ['review', 'goal', 'moments', 'records', 'deck']
    }

    const result = normalizeLayout(old, BIG)

    expect(result.hidden).toEqual(['review', 'goal', 'moments', 'records', 'deck', 'team'])
    expect(rectOf(result, 'team')).toBeDefined()
    expect(rectOf(result, 'deck')).toEqual(rectOf(old, 'deck'))
  })

  it('starts the records hidden in a layout saved before they existed', () => {
    const old: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.filter((tile) => tile.id !== 'records'),
      hidden: ['review', 'goal', 'moments']
    }

    const result = normalizeLayout(old, BIG)

    expect(result.hidden).toEqual(['review', 'goal', 'moments', 'records'])
    expect(rectOf(result, 'records')).toBeDefined()
  })

  it('keeps the first of a tile that appears twice, and a hidden id only once', () => {
    const base = defaultLayout(BIG)
    const saved: DisplayLayout = {
      tiles: [...base.tiles, { id: 'board', x: 0, y: 0, w: 400, h: 200 }],
      hidden: ['deck', 'deck']
    }

    const result = normalizeLayout(saved, BIG)

    expect(result.tiles.filter((tile) => tile.id === 'board')).toHaveLength(1)
    expect(rectOf(result, 'board')).toEqual(rectOf(base, 'board'))
    expect(result.hidden).toEqual(['deck'])
  })

  it('brings tiles that are off the screen or below their minimum size back into range', () => {
    const base = defaultLayout(BIG)
    const saved: DisplayLayout = {
      tiles: base.tiles.map((tile) =>
        tile.id === 'pace' ? { ...tile, x: 99_999, y: -50, w: 8, h: 8 } : tile
      ),
      hidden: []
    }

    const rect = rectOf(normalizeLayout(saved, BIG), 'pace')

    expect(rect.w).toBe(TILE_SPECS.pace.minWidth)
    expect(rect.h).toBe(TILE_SPECS.pace.minHeight)
    expect(rect.x + rect.w).toBeLessThanOrEqual(BIG.width)
    expect(rect.y).toBe(0)
  })
})

/** A layout as it was saved before tiles followed their content: no `fit`, no `placed`. */
function legacyOf(layout: DisplayLayout): DisplayLayout {
  return {
    ...layout,
    tiles: layout.tiles.map(({ id, x, y, w, h }) => ({ id, x, y, w, h }))
  }
}

describe('a layout saved before tiles followed their content', () => {
  it('has the tiles its user never touched follow their content and flow, and the others stay as they are', () => {
    const saved = legacyOf(
      setTileRect(
        setTileRect(defaultLayout(BIG), 'pace', { x: 800, y: 400, w: 512, h: 256 }, BIG),
        'deck',
        { x: 2128, y: 1096, w: 416, h: 480 },
        BIG
      )
    )

    const result = normalizeLayout(saved, BIG)

    expect(rectOf(result, 'board')).toMatchObject({ fit: 'content', placed: 'auto' })
    expect(rectOf(result, 'pace')).toMatchObject({ fit: 'content', placed: 'user', x: 800, y: 400 })
    expect(rectOf(result, 'deck')).toMatchObject({ fit: 'fixed', h: 480 })
  })

  it('gives a tile it never resized the width it starts with today', () => {
    const saved = legacyOf(defaultLayout(BIG))

    expect(rectOf(normalizeLayout(saved, BIG), 'support').w).toBe(TILE_SPECS.support.width)
  })

  it('widens a Support tile still at its old default width, so the Recover column is not cut off, and leaves any other width alone', () => {
    const withSupportWidth = (w: number): DisplayLayout => ({
      tiles: defaultLayout(BIG).tiles.map((tile) =>
        tile.id === 'support' ? { ...tile, w } : tile
      ),
      hidden: []
    })

    expect(rectOf(normalizeLayout(withSupportWidth(560), BIG), 'support').w).toBe(
      TILE_SPECS.support.width
    )
    expect(rectOf(normalizeLayout(withSupportWidth(576), BIG), 'support').w).toBe(576)
    expect(rectOf(normalizeLayout(withSupportWidth(400), BIG), 'support').w).toBe(400)
  })

  it('keeps what a layout with the fields says, whatever the old defaults were', () => {
    const saved: DisplayLayout = {
      tiles: defaultLayout(BIG).tiles.map((tile) =>
        tile.id === 'board' ? { ...tile, fit: 'fixed', placed: 'user' } : tile
      ),
      hidden: []
    }

    expect(rectOf(normalizeLayout(saved, BIG), 'board')).toMatchObject({
      fit: 'fixed',
      placed: 'user'
    })
  })
})

describe('tileHeightFor', () => {
  it('is the content, its frame and the room for the title, on the grid', () => {
    expect(tileHeightFor(300)).toBe(Math.ceil((300 + 22 + HEADER_ALLOWANCE) / SNAP) * SNAP)
    expect(tileHeightFor(300) % SNAP).toBe(0)
  })
})

describe('effectiveLayout', () => {
  const start = defaultLayout(BIG)

  it('makes a tile that follows its content as tall as its content measured', () => {
    const shown = effectiveLayout(start, { damage: 401 }, BIG)

    expect(rectOf(shown, 'damage').h).toBe(408)
  })

  it('leaves a tile the user gave a height alone', () => {
    const fixed = setTileRect(start, 'damage', { x: 2096, y: 544, w: 448, h: 200 }, BIG, {
      fit: 'fixed'
    })

    expect(rectOf(effectiveLayout(fixed, { damage: 600 }, BIG), 'damage').h).toBe(200)
  })

  it('gives a tile at least its minimum and at most what the display holds', () => {
    const shown = effectiveLayout(start, { deck: 8, win: 99_999 }, BIG)

    expect(rectOf(shown, 'deck').h).toBe(TILE_SPECS.deck.minHeight)
    expect(rectOf(shown, 'win').h).toBe(BIG.height - 2 * SCREEN_MARGIN)
  })

  it('lays the tiles that flow out again around the heights, starting a column when one is full', () => {
    const before = rectOf(start, 'deck')

    const shown = effectiveLayout(start, { support: 384 }, BIG)

    const support = rectOf(shown, 'support')
    const deck = rectOf(shown, 'deck')
    expect(before.y).toBeGreaterThan(support.y) // the default has deck under support in the first column
    expect(deck.y).toBe(SCREEN_MARGIN) // 384 more on support pushes deck into the next column
    expect(deck.x + deck.w).toBeLessThan(support.x)
  })

  it('leaves a tile the user placed where it is, and a tile that is hidden out of the flow', () => {
    const placed = setTileRect(start, 'support', { x: 96, y: 96, w: 560, h: 232 }, BIG, {
      placed: 'user'
    })
    const withoutDeck = hideTile(placed, 'deck')

    const shown = effectiveLayout(withoutDeck, { damage: 600 }, BIG)

    expect(rectOf(shown, 'support')).toMatchObject({ x: 96, y: 96 })
    expect(rectOf(shown, 'deck')).toEqual(rectOf(withoutDeck, 'deck'))
  })

  it.each(DISPLAYS.filter((display) => display.height >= 1080))(
    'puts no two tiles that flow on top of each other on a $width x $height display',
    (display) => {
      const heights = { board: 240, pace: 320, damage: 360, support: 296, deck: 384, win: 312 }

      const shown = visibleTiles(effectiveLayout(defaultLayout(display), heights, display))

      for (const a of shown) {
        for (const b of shown) if (a.id !== b.id) expect(overlap(a, b)).toBe(false)
      }
    }
  )

  it('does not change the layout it was given', () => {
    const before = JSON.stringify(start)

    effectiveLayout(start, { damage: 600 }, BIG)

    expect(JSON.stringify(start)).toBe(before)
  })
})

describe('fitTile', () => {
  it('gives a tile back its default width, a height that follows its content, and its place in the flow', () => {
    const changed = setTileRect(
      defaultLayout(BIG),
      'damage',
      { x: 400, y: 300, w: 600, h: 700 },
      BIG,
      { fit: 'fixed', placed: 'user' }
    )

    const fitted = fitTile(changed, 'damage', BIG)

    expect(rectOf(fitted, 'damage')).toMatchObject({
      w: TILE_SPECS.damage.width,
      h: TILE_SPECS.damage.height,
      fit: 'content',
      placed: 'auto'
    })
  })
})
