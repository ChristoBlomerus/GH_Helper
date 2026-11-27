import type { AppStatus } from '../../../shared/appStatus'
import type { AskView } from '../../../shared/ask'
import type { GhCoachApi } from '../../../shared/ghcoachApi'
import {
  EMPTY_LAYOUT_FILE,
  type DisplayInfo,
  type LayoutCommand,
  type LayoutFile
} from '../../../shared/layout'
import type { OverlayMode } from '../../../shared/overlayMode'
import type { StateMessage } from '../../../shared/protocol'

type Channel = 'mode' | 'state' | 'status' | 'display' | 'command' | 'ask'

export const TEST_DISPLAY: DisplayInfo = { key: '1920x1080@1', width: 1920, height: 1080 }

export interface FakeBridgeOptions {
  /** What `getLayout` answers; empty by default (nothing saved). */
  layout?: LayoutFile
  /** What `getDisplay` answers; a 1920x1080 display by default. */
  display?: DisplayInfo | null
}

export interface FakeBridge {
  pushMode(mode: OverlayMode): void
  pushState(state: StateMessage): void
  pushStatus(status: AppStatus): void
  pushDisplay(display: DisplayInfo): void
  pushCommand(command: LayoutCommand): void
  pushAsk(view: AskView): void
  /** Every layout the page asked to save, in order. */
  readonly saved: LayoutFile[]
  /** How many callbacks are subscribed on each channel right now, so a leaked subscription shows up. */
  listenerCount(channel: Channel): number
}

/** Puts a stand-in for the preload bridge on `window.ghcoach`; tests push values through the returned functions. */
export function installFakeBridge(options: FakeBridgeOptions = {}): FakeBridge {
  const listeners: Record<Channel, Set<(value: never) => void>> = {
    mode: new Set(),
    state: new Set(),
    status: new Set(),
    display: new Set(),
    command: new Set(),
    ask: new Set()
  }
  const saved: LayoutFile[] = []

  function subscribe<T>(channel: Channel, callback: (value: T) => void): () => void {
    const entry = callback as (value: never) => void
    listeners[channel].add(entry)
    return () => {
      listeners[channel].delete(entry)
    }
  }

  function push<T>(channel: Channel, value: T): void {
    for (const callback of [...listeners[channel]]) (callback as (value: T) => void)(value)
  }

  const bridge: GhCoachApi = {
    onMode: (callback) => subscribe('mode', callback),
    onState: (callback) => subscribe('state', callback),
    onStatus: (callback) => subscribe('status', callback),
    onDisplay: (callback) => subscribe('display', callback),
    onCommand: (callback) => subscribe('command', callback),
    onAsk: (callback) => subscribe('ask', callback),
    getDisplay: () =>
      Promise.resolve(options.display === undefined ? TEST_DISPLAY : options.display),
    getLayout: () => Promise.resolve(options.layout ?? EMPTY_LAYOUT_FILE),
    saveLayout: (layout) => {
      saved.push(layout)
      return Promise.resolve(true)
    }
  }
  window.ghcoach = bridge
  return {
    pushMode: (mode) => push('mode', mode),
    pushState: (state) => push('state', state),
    pushStatus: (status) => push('status', status),
    pushDisplay: (display) => push('display', display),
    pushCommand: (command) => push('command', command),
    pushAsk: (view) => push('ask', view),
    saved,
    listenerCount: (channel) => listeners[channel].size
  }
}

export function removeFakeBridge(): void {
  delete window.ghcoach
}
