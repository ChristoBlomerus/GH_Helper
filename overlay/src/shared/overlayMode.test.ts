import { describe, expect, test } from 'vitest'
import { isOverlayMode, toggleEdit, toggleVisibility } from './overlayMode'

describe('toggleVisibility (F9)', () => {
  test.each([
    ['hidden', 'view'],
    ['view', 'hidden'],
    ['edit', 'hidden']
  ] as const)('%s -> %s', (from, to) => {
    expect(toggleVisibility(from)).toBe(to)
  })
})

describe('toggleEdit (Shift+F9)', () => {
  test.each([
    ['hidden', 'edit'],
    ['view', 'edit'],
    ['edit', 'view']
  ] as const)('%s -> %s', (from, to) => {
    expect(toggleEdit(from)).toBe(to)
  })
})

describe('isOverlayMode', () => {
  test.each(['hidden', 'view', 'edit'])('accepts %s', (value) => {
    expect(isOverlayMode(value)).toBe(true)
  })

  test.each([undefined, null, 1, {}, 'EDIT', 'show', ''])('rejects %s', (value) => {
    expect(isOverlayMode(value)).toBe(false)
  })
})
