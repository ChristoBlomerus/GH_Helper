// @vitest-environment node
import { describe, expect, test } from 'vitest'
import { displayInfoSchema } from '../shared/layout'
import { toDisplayInfo } from './displayInfo'

describe('toDisplayInfo', () => {
  test('keys the display by its size and scale, and gives the size to lay tiles out in', () => {
    expect(toDisplayInfo({ width: 2560, height: 1440, scaleFactor: 1.25 })).toEqual({
      key: '2560x1440@1.25',
      width: 2560,
      height: 1440
    })
  })

  test('gives a whole-pixel size, also for a fractional one', () => {
    const info = toDisplayInfo({ width: 1536.4, height: 864.6, scaleFactor: 1.25 })

    expect(info.width).toBe(1536)
    expect(info.height).toBe(865)
    expect(displayInfoSchema.safeParse(info).success).toBe(true)
  })

  test('uses the given key instead when one is forced (the end-to-end tests do this for a second display)', () => {
    expect(toDisplayInfo({ width: 1920, height: 1080, scaleFactor: 1 }, 'second-display').key).toBe(
      'second-display'
    )
  })
})
