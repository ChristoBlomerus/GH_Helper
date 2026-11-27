import { displayKey, type DisplayInfo } from '../shared/layout'

/** The parts of an Electron display the layout needs. */
export interface DisplaySize {
  width: number
  height: number
  scaleFactor: number
}

/**
 * What the page is told about the display: the key its layout is saved under, and the size to lay tiles out in (whole pixels).
 * `forcedKey` replaces the key so the end-to-end tests can stand in for a second monitor.
 */
export function toDisplayInfo(display: DisplaySize, forcedKey?: string): DisplayInfo {
  const width = Math.round(display.width)
  const height = Math.round(display.height)
  return {
    key: forcedKey ?? displayKey(width, height, display.scaleFactor),
    width,
    height
  }
}
