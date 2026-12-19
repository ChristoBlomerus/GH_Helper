import type { MenuItemConstructorOptions } from 'electron'
import { CARD_SHARING_LABELS, CARD_SHARING_MODES, type CardSharing } from '../shared/cardSharing'
import type { OverlayMode } from '../shared/overlayMode'
import type { Hotkeys } from './hotkeys'

export interface TrayDisplay {
  id: number
  width: number
  height: number
  scaleFactor: number
  isPrimary: boolean
}

export interface TrayMenuState {
  mode: OverlayMode
  displays: readonly TrayDisplay[]
  selectedDisplayId: number
  /** Hotkeys that could not be registered, shown so the user knows to use the tray instead. */
  hotkeyFailures: readonly string[]
  hotkeys: Hotkeys
  /** 0.3 to 1. */
  opacity: number
  /** What the host is doing, as one line (see describeStatus). */
  statusLine: string
  /** The game folder, BepInEx and plugin versions, one line each (see describeModStatus). */
  gamePluginLines: readonly string[]
  /** Whose cards the plugin lists, as the user chose (docs/phase-4-plan.md §4c). */
  cardSharing: CardSharing
  /** The plugin's folder is known, so the choice can reach the plugin; otherwise the choices are shown but disabled. */
  canChooseSharing: boolean
}

export interface TrayMenuActions {
  toggleVisibility(): void
  toggleEdit(): void
  /** "What should I do next?": asks the host for the best plays now; the answer shows in the Ask tile. */
  ask(): void
  /** Switches to edit mode and puts every tile back at its default place (the page offers an undo). */
  resetLayout(): void
  selectDisplay(displayId: number): void
  setOpacity(opacity: number): void
  chooseJournalFolder(): void
  chooseRulesFolder(): void
  installGamePlugin(): void
  removeGamePlugin(): void
  chooseGameFolder(): void
  /** Tells the plugin whose cards to list (it takes effect at the next phase) and remembers the choice. */
  setCardSharing(mode: CardSharing): void
  openDataFolder(): void
  quit(): void
}

const MAX_LABEL = 120

/** Text that comes from outside (a folder name, the host's message) as a menu label: one `&` would mark an accelerator on Windows, and a long path would make the menu huge. */
export function menuLabel(text: string): string {
  const shown = text.length > MAX_LABEL ? `${text.slice(0, MAX_LABEL - 1)}…` : text
  return shown.replace(/&/g, '&&')
}

/** The opacity choices in the tray; the lowest is the lowest the settings accept. */
export const OPACITY_STEPS: readonly number[] = [1, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3]

export function describeDisplay(display: TrayDisplay, index: number): string {
  return `Display ${index + 1}: ${display.width}×${display.height}${display.isPrimary ? ' (primary)' : ''}`
}

function nearestStep(opacity: number): number {
  return OPACITY_STEPS.reduce((best, step) =>
    Math.abs(step - opacity) < Math.abs(best - opacity) ? step : best
  )
}

/** The tray's context menu as plain data; the Electron wiring turns it into a real `Menu`. */
export function buildTrayMenu(
  state: TrayMenuState,
  actions: TrayMenuActions
): MenuItemConstructorOptions[] {
  const selectedOpacity = nearestStep(state.opacity)
  const items: MenuItemConstructorOptions[] = [
    {
      label: `${state.mode === 'hidden' ? 'Show' : 'Hide'} overlay (${state.hotkeys.toggle})`,
      click: actions.toggleVisibility
    },
    {
      // The edit hotkey opens the toolbar: Home, where the tiles are moved, added and removed, and each tile's full view.
      label: `Toolbar and layout (${state.hotkeys.edit})`,
      type: 'checkbox',
      checked: state.mode === 'edit',
      click: actions.toggleEdit
    },
    { label: 'Reset layout', click: actions.resetLayout },
    { label: `What should I do next? (${state.hotkeys.ask})`, click: actions.ask },
    { type: 'separator' },
    {
      label: 'Display',
      submenu: state.displays.map((display, index) => ({
        label: describeDisplay(display, index),
        type: 'radio',
        checked: display.id === state.selectedDisplayId,
        click: () => actions.selectDisplay(display.id)
      }))
    },
    {
      label: 'Opacity',
      submenu: OPACITY_STEPS.map((step) => ({
        label: `${Math.round(step * 100)}%`,
        type: 'radio',
        checked: step === selectedOpacity,
        click: () => actions.setOpacity(step)
      }))
    },
    { type: 'separator' },
    { label: 'Journal folder…', click: actions.chooseJournalFolder },
    { label: 'Rules export folder…', click: actions.chooseRulesFolder },
    {
      label: 'Game plugin',
      submenu: [
        ...state.gamePluginLines.map((line) => ({ label: menuLabel(line), enabled: false })),
        { type: 'separator' },
        { label: 'Install or update plugin', click: actions.installGamePlugin },
        { label: 'Remove plugin…', click: actions.removeGamePlugin },
        { label: 'Choose game folder…', click: actions.chooseGameFolder },
        { type: 'separator' },
        {
          label: 'Cards shared',
          submenu: [
            ...CARD_SHARING_MODES.map((mode) => ({
              label: CARD_SHARING_LABELS[mode],
              type: 'radio' as const,
              checked: state.cardSharing === mode,
              enabled: state.canChooseSharing,
              click: () => actions.setCardSharing(mode)
            })),
            ...(state.canChooseSharing
              ? []
              : [
                  { type: 'separator' as const },
                  { label: 'Needs the game plugin: install it first', enabled: false }
                ])
          ]
        }
      ]
    },
    { label: state.statusLine, enabled: false },
    { label: 'Open data folder', click: actions.openDataFolder }
  ]
  if (state.hotkeyFailures.length > 0) {
    items.push({
      label: `Hotkey not available: ${state.hotkeyFailures.join(', ')}`,
      enabled: false
    })
  }
  items.push({ type: 'separator' }, { label: 'Quit', click: actions.quit })
  return items
}
