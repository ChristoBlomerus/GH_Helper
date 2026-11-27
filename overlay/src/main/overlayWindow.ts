import { BrowserWindow, type Display } from 'electron'
import { OVERLAY_MODE_CHANNEL, type OverlayMode } from '../shared/overlayMode'
import { overlayWindowOptions } from './windowOptions'

export interface OverlayWindow {
  readonly mode: OverlayMode
  setMode(mode: OverlayMode): void
  moveTo(display: Display): void
  /** 0.3 to 1: how see-through the whole overlay is. */
  setOpacity(opacity: number): void
  /** Pushes a value to the page on one of the fixed channels; does nothing once the window is gone. */
  send(channel: string, payload: unknown): void
  /** True if this IPC sender is the overlay's own page (so nothing else is answered on the layout channels). */
  owns(sender: unknown): boolean
}

interface OverlayWindowSource {
  display: Display
  preloadPath: string
  /** Called each time the page has finished loading, so the caller can push what the page needs to start with. */
  onPageLoaded?: () => void
  /** The Vite dev server's address while developing; otherwise the built page is loaded from `file`. */
  url?: string
  file: string
}

/**
 * The thin Electron layer around the overlay window (the pure choices live in windowOptions.ts and shared/overlayMode.ts).
 * In `view` and `hidden` it ignores the mouse, so every click reaches the game; in `edit` it takes mouse events.
 * It is never focusable, so the game keeps keyboard focus in every mode.
 */
export function createOverlayWindow(source: OverlayWindowSource): OverlayWindow {
  const window = new BrowserWindow(overlayWindowOptions(source.display.bounds, source.preloadPath))
  // Windows clamps a new window to the work area (the display minus the taskbar); setting the bounds afterwards isn't clamped,
  // so the overlay covers the whole display, as a borderless game does.
  window.setBounds(source.display.bounds)
  let mode: OverlayMode = 'hidden'

  const pushMode = (): void => {
    if (!window.isDestroyed()) window.webContents.send(OVERLAY_MODE_CHANNEL, mode)
  }

  window.webContents.setWindowOpenHandler(() => ({ action: 'deny' }))
  window.webContents.on('will-navigate', (event) => event.preventDefault())
  window.webContents.on('will-redirect', (event) => event.preventDefault())
  window.webContents.on('did-finish-load', () => {
    pushMode()
    source.onPageLoaded?.()
  })

  // A page that cannot load (the dev server is down) leaves a blank overlay; it is not an unhandled rejection.
  const loaded = source.url ? window.loadURL(source.url) : window.loadFile(source.file)
  loaded.catch((error: unknown) => console.error('The overlay page failed to load:', error))

  return {
    get mode() {
      return mode
    },
    setMode(next) {
      mode = next
      if (next === 'hidden') {
        window.hide()
      } else {
        window.setIgnoreMouseEvents(next === 'view')
        // 'screen-saver' is the highest level: it keeps the overlay above a borderless-fullscreen game.
        window.setAlwaysOnTop(true, 'screen-saver')
        if (!window.isVisible()) window.showInactive()
      }
      pushMode()
    },
    moveTo(display) {
      window.setBounds(display.bounds)
    },
    setOpacity(opacity) {
      if (!window.isDestroyed()) window.setOpacity(opacity)
    },
    send(channel, payload) {
      if (!window.isDestroyed()) window.webContents.send(channel, payload)
    },
    owns(sender) {
      return !window.isDestroyed() && sender === window.webContents
    }
  }
}
