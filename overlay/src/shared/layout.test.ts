import { describe, expect, it } from 'vitest'
import {
  displayKey,
  EMPTY_LAYOUT_FILE,
  layoutFileSchema,
  MAX_DISPLAYS,
  parseLayoutFile,
  TILE_IDS
} from './layout'

const tiles = TILE_IDS.map((id, index) => ({ id, x: 8 * index, y: 16, w: 320, h: 120 }))

describe('displayKey', () => {
  it('joins size and scale, with no trailing zeros', () => {
    expect(displayKey(2560, 1440, 1.25)).toBe('2560x1440@1.25')
    expect(displayKey(1920, 1080, 1)).toBe('1920x1080@1')
  })

  it('rounds the scale so a float wobble keeps the same key', () => {
    expect(displayKey(2560, 1440, 1.2500000001)).toBe('2560x1440@1.25')
  })
})

describe('parseLayoutFile', () => {
  it('reads a valid file', () => {
    const text = JSON.stringify({
      v: 1,
      displays: { '2560x1440@1': { tiles, hidden: ['deck'] } }
    })

    expect(parseLayoutFile(text)).toEqual({
      file: { v: 1, displays: { '2560x1440@1': { tiles, hidden: ['deck'] } } },
      corrupt: false
    })
  })

  it('treats text that is not JSON, not an object, or not version 1 as corrupt and gives an empty file', () => {
    for (const text of [
      '{broken',
      '[]',
      '"x"',
      'null',
      '{"v":2,"displays":{}}',
      '{"displays":{}}'
    ]) {
      expect(parseLayoutFile(text)).toEqual({ file: EMPTY_LAYOUT_FILE, corrupt: true })
    }
  })

  it('keeps the displays that are fine when one is damaged', () => {
    const text = JSON.stringify({
      v: 1,
      displays: {
        good: { tiles, hidden: [] },
        bad: { tiles: 'nope', hidden: [] },
        alsoBad: null
      }
    })

    const { file, corrupt } = parseLayoutFile(text)

    expect(corrupt).toBe(false)
    expect(Object.keys(file.displays)).toEqual(['good'])
  })

  it('drops a tile with an unknown id or a non-integer or non-positive size, and a hidden id it does not know', () => {
    const text = JSON.stringify({
      v: 1,
      displays: {
        d: {
          tiles: [
            { id: 'board', x: 0, y: 0, w: 100, h: 100 },
            { id: 'nonsense', x: 0, y: 0, w: 100, h: 100 },
            { id: 'pace', x: 0.5, y: 0, w: 100, h: 100 },
            { id: 'damage', x: 0, y: 0, w: 0, h: 100 }
          ],
          hidden: ['deck', 'nonsense']
        }
      }
    })

    const { file } = parseLayoutFile(text)

    expect(file.displays.d.tiles.map((tile) => tile.id)).toEqual(['board'])
    expect(file.displays.d.hidden).toEqual(['deck'])
  })

  it('keeps no more than the allowed number of displays', () => {
    const displays = Object.fromEntries(
      Array.from({ length: MAX_DISPLAYS + 5 }, (_, i) => [`d${i}`, { tiles, hidden: [] }])
    )

    const { file } = parseLayoutFile(JSON.stringify({ v: 1, displays }))

    expect(Object.keys(file.displays)).toHaveLength(MAX_DISPLAYS)
  })

  it('keeps no more tiles or hidden ids per display than there are tiles', () => {
    const many = Array.from({ length: 500 }, () => tiles[0])
    const text = JSON.stringify({
      v: 1,
      displays: { d: { tiles: many, hidden: many.map(() => 'deck') } }
    })

    const { file } = parseLayoutFile(text)

    expect(file.displays.d.tiles).toHaveLength(TILE_IDS.length)
    expect(file.displays.d.hidden).toHaveLength(TILE_IDS.length)
  })

  it('does not let a __proto__ key from the file reach the prototype', () => {
    const { file } = parseLayoutFile('{"v":1,"displays":{"__proto__":{"tiles":[],"hidden":[]}}}')

    expect(Object.getPrototypeOf(file.displays)).toBe(Object.prototype)
    expect(({} as Record<string, unknown>).tiles).toBeUndefined()
  })
})

describe('layoutFileSchema', () => {
  it('is what the main process checks a layout from the page against', () => {
    expect(
      layoutFileSchema.safeParse({ v: 1, displays: { d: { tiles, hidden: [] } } }).success
    ).toBe(true)
    expect(
      layoutFileSchema.safeParse({ v: 1, displays: { d: { tiles: [{ id: 'x' }], hidden: [] } } })
        .success
    ).toBe(false)
    expect(layoutFileSchema.safeParse({ v: 1 }).success).toBe(false)
  })

  it('refuses a display with more tiles or hidden ids than there are tiles', () => {
    const many = Array.from({ length: TILE_IDS.length + 1 }, () => tiles[0])

    expect(
      layoutFileSchema.safeParse({ v: 1, displays: { d: { tiles: many, hidden: [] } } }).success
    ).toBe(false)
    expect(
      layoutFileSchema.safeParse({
        v: 1,
        displays: { d: { tiles, hidden: many.map(() => 'deck') } }
      }).success
    ).toBe(false)
  })
})
