// @vitest-environment node
import { describe, expect, test, vi } from 'vitest'
import { DEFAULT_HOTKEYS, registerHotkeys, type ShortcutRegistrar } from './hotkeys'

function fakeRegistrar(
  rejected: string[] = [],
  throwing: string[] = []
): ShortcutRegistrar & { handlers: Map<string, () => void> } {
  const handlers = new Map<string, () => void>()
  return {
    handlers,
    register: (accelerator, handler) => {
      if (throwing.includes(accelerator)) throw new Error('invalid accelerator')
      if (rejected.includes(accelerator)) return false
      handlers.set(accelerator, handler)
      return true
    }
  }
}

describe('registerHotkeys', () => {
  test('registers F9, Shift+F9 and F10 by default', () => {
    expect(DEFAULT_HOTKEYS).toEqual({ toggle: 'F9', edit: 'Shift+F9', ask: 'F10' })
  })

  test('wires each key to its action', () => {
    const registrar = fakeRegistrar()
    const actions = { toggleVisibility: vi.fn(), toggleEdit: vi.fn(), ask: vi.fn() }

    const result = registerHotkeys(registrar, DEFAULT_HOTKEYS, actions)

    registrar.handlers.get('F9')?.()
    registrar.handlers.get('Shift+F9')?.()
    registrar.handlers.get('F10')?.()
    expect(actions.toggleVisibility).toHaveBeenCalledTimes(1)
    expect(actions.toggleEdit).toHaveBeenCalledTimes(1)
    expect(actions.ask).toHaveBeenCalledTimes(1)
    expect(result.failed).toEqual([])
  })

  test('reports a key another program already holds, and still registers the others', () => {
    const registrar = fakeRegistrar(['F9'])

    const result = registerHotkeys(registrar, DEFAULT_HOTKEYS, {
      toggleVisibility: vi.fn(),
      toggleEdit: vi.fn(),
      ask: vi.fn()
    })

    expect(result.failed).toEqual(['F9'])
    expect(registrar.handlers.has('Shift+F9')).toBe(true)
    expect(registrar.handlers.has('F10')).toBe(true)
  })

  test('reports the ask key when it cannot be had, so the tray is the way to ask', () => {
    const registrar = fakeRegistrar(['F10'])

    const result = registerHotkeys(registrar, DEFAULT_HOTKEYS, {
      toggleVisibility: vi.fn(),
      toggleEdit: vi.fn(),
      ask: vi.fn()
    })

    expect(result.failed).toEqual(['F10'])
  })

  test('reports an invalid accelerator instead of throwing', () => {
    const registrar = fakeRegistrar([], ['Nope+F1'])

    const result = registerHotkeys(
      registrar,
      { toggle: 'Nope+F1', edit: 'Shift+F9', ask: 'F10' },
      { toggleVisibility: vi.fn(), toggleEdit: vi.fn(), ask: vi.fn() }
    )

    expect(result.failed).toEqual(['Nope+F1'])
  })
})
