import type { BrowserWindowConstructorOptions, Rectangle } from 'electron'

/**
 * The overlay window: transparent, frameless, always on top, and never the active window, so the game keeps keyboard focus.
 * The renderer is sandboxed and isolated; it talks to the main process only through the preload bridge.
 */
export function overlayWindowOptions(
  bounds: Rectangle,
  preloadPath: string
): BrowserWindowConstructorOptions {
  return {
    x: bounds.x,
    y: bounds.y,
    width: bounds.width,
    height: bounds.height,
    transparent: true,
    frame: false,
    focusable: false,
    skipTaskbar: true,
    resizable: false,
    movable: false,
    hasShadow: false,
    alwaysOnTop: true,
    show: false,
    webPreferences: {
      preload: preloadPath,
      sandbox: true,
      contextIsolation: true,
      nodeIntegration: false,
      webSecurity: true,
      // Without this Chromium slows timers of a window it thinks is hidden behind the game.
      backgroundThrottling: false
    }
  }
}
