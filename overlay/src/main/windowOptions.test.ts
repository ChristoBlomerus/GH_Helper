// @vitest-environment node
import { describe, expect, test } from 'vitest'
import { overlayWindowOptions } from './windowOptions'

const bounds = { x: 1920, y: 0, width: 2560, height: 1440 }

describe('overlayWindowOptions', () => {
  const options = overlayWindowOptions(bounds, '/app/preload/index.js')

  test('covers exactly the chosen display', () => {
    expect(options).toMatchObject(bounds)
  })

  test('is transparent, frameless and never takes focus or a taskbar button', () => {
    expect(options).toMatchObject({
      transparent: true,
      frame: false,
      focusable: false,
      skipTaskbar: true,
      resizable: false,
      movable: false,
      hasShadow: false,
      alwaysOnTop: true,
      show: false
    })
  })

  test('keeps the renderer isolated: sandbox, context isolation, no Node', () => {
    expect(options.webPreferences).toMatchObject({
      preload: '/app/preload/index.js',
      sandbox: true,
      contextIsolation: true,
      nodeIntegration: false,
      webSecurity: true
    })
  })

  test('keeps updating while the game has focus', () => {
    expect(options.webPreferences?.backgroundThrottling).toBe(false)
  })

  test('does not mutate the bounds it was given', () => {
    const input = { ...bounds }
    overlayWindowOptions(input, 'p')
    expect(input).toEqual(bounds)
  })
})
