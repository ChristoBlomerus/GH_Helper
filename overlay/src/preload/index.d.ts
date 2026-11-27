import type { GhCoachApi } from '../shared/ghcoachApi'

declare global {
  interface Window {
    /** Missing when the page runs outside Electron (a plain browser, a test without the fake bridge). */
    ghcoach?: GhCoachApi
  }
}
