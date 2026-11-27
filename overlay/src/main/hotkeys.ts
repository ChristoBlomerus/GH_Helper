export interface Hotkeys {
  /** Show or hide the overlay. */
  toggle: string
  /** Start or finish editing the layout. */
  edit: string
  /** "What should I do next?": asks the host for the best plays now (docs/phase-3-plan.md, P3-M6). */
  ask: string
}

/** Chosen to stay clear of the game's own bindings; configurable from settings in M3. */
export const DEFAULT_HOTKEYS: Hotkeys = { toggle: 'F9', edit: 'Shift+F9', ask: 'F10' }

/** The part of Electron's `globalShortcut` the app uses, so tests don't need Electron. */
export interface ShortcutRegistrar {
  register(accelerator: string, handler: () => void): boolean
}

export interface HotkeyActions {
  toggleVisibility(): void
  toggleEdit(): void
  ask(): void
}

/**
 * Registers the global hotkeys. A key another program already holds (register returns false) or an invalid one
 * (register throws) is reported, never fatal: the tray menu still works.
 */
export function registerHotkeys(
  registrar: ShortcutRegistrar,
  keys: Hotkeys,
  actions: HotkeyActions
): { failed: string[] } {
  const wanted: [string, () => void][] = [
    [keys.toggle, actions.toggleVisibility],
    [keys.edit, actions.toggleEdit],
    [keys.ask, actions.ask]
  ]
  const failed = wanted
    .filter(([accelerator, handler]) => !tryRegister(registrar, accelerator, handler))
    .map(([accelerator]) => accelerator)
  return { failed }
}

function tryRegister(
  registrar: ShortcutRegistrar,
  accelerator: string,
  handler: () => void
): boolean {
  try {
    return registrar.register(accelerator, handler)
  } catch {
    return false
  }
}
