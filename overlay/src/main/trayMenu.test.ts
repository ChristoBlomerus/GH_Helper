// @vitest-environment node
import { describe, expect, test, vi } from 'vitest'
import {
  buildTrayMenu,
  describeDisplay,
  OPACITY_STEPS,
  type TrayMenuActions,
  type TrayMenuState
} from './trayMenu'

const displays = [
  { id: 1, width: 2560, height: 1440, scaleFactor: 1.25, isPrimary: true },
  { id: 2, width: 1920, height: 1080, scaleFactor: 1, isPrimary: false }
]

function actions(): TrayMenuActions {
  return {
    toggleVisibility: vi.fn(),
    toggleEdit: vi.fn(),
    ask: vi.fn(),
    resetLayout: vi.fn(),
    selectDisplay: vi.fn(),
    setOpacity: vi.fn(),
    chooseJournalFolder: vi.fn(),
    chooseRulesFolder: vi.fn(),
    installGamePlugin: vi.fn(),
    removeGamePlugin: vi.fn(),
    chooseGameFolder: vi.fn(),
    setCardSharing: vi.fn(),
    openDataFolder: vi.fn(),
    quit: vi.fn()
  }
}

function state(overrides: Partial<TrayMenuState> = {}): TrayMenuState {
  return {
    mode: 'view',
    displays,
    selectedDisplayId: 1,
    hotkeyFailures: [],
    hotkeys: { toggle: 'F9', edit: 'Shift+F9', ask: 'F10' },
    opacity: 1,
    statusLine: 'Host starting…',
    gamePluginLines: ['Game: D:\\Gloomhaven', 'BepInEx 5.4.23.6', 'GhCoach plugin 0.2.0'],
    cardSharing: 'yours',
    canChooseSharing: true,
    ...overrides
  }
}

function labelled(
  menu: Electron.MenuItemConstructorOptions[],
  label: string
): Electron.MenuItemConstructorOptions {
  const item = menu.find((entry) => entry.label?.startsWith(label))
  if (item === undefined) throw new Error(`no menu item starting with "${label}"`)
  return item
}

describe('describeDisplay', () => {
  test('numbers the display, shows its size and marks the primary', () => {
    expect(describeDisplay(displays[0], 0)).toBe('Display 1: 2560×1440 (primary)')
    expect(describeDisplay(displays[1], 1)).toBe('Display 2: 1920×1080')
  })
})

describe('buildTrayMenu', () => {
  test('offers hide while the overlay is showing, and show while hidden', () => {
    expect(buildTrayMenu(state({ mode: 'view' }), actions())[0].label).toBe('Hide overlay (F9)')
    expect(buildTrayMenu(state({ mode: 'edit' }), actions())[0].label).toBe('Hide overlay (F9)')
    expect(buildTrayMenu(state({ mode: 'hidden' }), actions())[0].label).toBe('Show overlay (F9)')
  })

  test('the toolbar and layout item is a checkbox that is ticked in edit mode only', () => {
    const edit = (mode: TrayMenuState['mode']): boolean | undefined =>
      buildTrayMenu(state({ mode }), actions()).find((item) =>
        item.label?.startsWith('Toolbar and layout')
      )?.checked
    expect(edit('edit')).toBe(true)
    expect(edit('view')).toBe(false)
    expect(edit('hidden')).toBe(false)
  })

  test('lists every display as a radio item with the selected one ticked', () => {
    const submenu = buildTrayMenu(state({ selectedDisplayId: 2 }), actions()).find(
      (item) => item.label === 'Display'
    )?.submenu as Electron.MenuItemConstructorOptions[]

    expect(submenu.map((item) => item.label)).toEqual([
      'Display 1: 2560×1440 (primary)',
      'Display 2: 1920×1080'
    ])
    expect(submenu.map((item) => item.checked)).toEqual([false, true])
    expect(submenu.every((item) => item.type === 'radio')).toBe(true)
  })

  test('menu clicks call the matching action', () => {
    const a = actions()
    const menu = buildTrayMenu(state(), a)
    const click = (label: string): void => {
      const item = menu.find((entry) => entry.label?.startsWith(label))
      ;(item?.click as () => void)()
    }

    click('Hide overlay')
    click('Toolbar and layout')
    click('Quit')
    ;(
      (
        menu.find((item) => item.label === 'Display')
          ?.submenu as Electron.MenuItemConstructorOptions[]
      )[1].click as () => void
    )()

    expect(a.toggleVisibility).toHaveBeenCalledTimes(1)
    expect(a.toggleEdit).toHaveBeenCalledTimes(1)
    expect(a.quit).toHaveBeenCalledTimes(1)
    expect(a.selectDisplay).toHaveBeenCalledWith(2)
  })

  test('reset layout sits under the toolbar and layout item and calls its action', () => {
    const a = actions()
    const menu = buildTrayMenu(state(), a)

    const editIndex = menu.findIndex((item) => item.label?.startsWith('Toolbar and layout'))
    expect(menu[editIndex + 1].label).toBe('Reset layout')
    ;(menu[editIndex + 1].click as () => void)()

    expect(a.resetLayout).toHaveBeenCalledTimes(1)
  })

  test('asks "what should I do next?" from the tray, with its hotkey in the label, so a taken key is no loss', () => {
    const a = actions()
    const menu = buildTrayMenu(state(), a)

    const item = labelled(menu, 'What should I do next?')
    expect(item.label).toBe('What should I do next? (F10)')
    ;(item.click as () => void)()

    expect(a.ask).toHaveBeenCalledTimes(1)
  })

  test('names the hotkeys that could not be registered', () => {
    const item = buildTrayMenu(state({ hotkeyFailures: ['F9'] }), actions()).find((entry) =>
      entry.label?.includes('not available')
    )

    expect(item?.label).toBe('Hotkey not available: F9')
    expect(item?.enabled).toBe(false)
  })

  test('has no warning item when every hotkey registered', () => {
    expect(
      buildTrayMenu(state(), actions()).some((entry) => entry.label?.includes('not available'))
    ).toBe(false)
  })

  test('shows the hotkeys from the settings in the labels', () => {
    const menu = buildTrayMenu(
      state({ hotkeys: { toggle: 'F7', edit: 'Ctrl+F7', ask: 'F8' } }),
      actions()
    )

    expect(menu[0].label).toBe('Hide overlay (F7)')
    expect(labelled(menu, 'Toolbar and layout').label).toBe('Toolbar and layout (Ctrl+F7)')
    expect(labelled(menu, 'What should I do next?').label).toBe('What should I do next? (F8)')
  })

  test('shows the status line as a disabled item', () => {
    const item = labelled(
      buildTrayMenu(state({ statusLine: 'j.ndjson · 5 lines' }), actions()),
      'j.ndjson'
    )

    expect(item.enabled).toBe(false)
  })

  test('offers opacity steps as radios with the current one ticked, and calls setOpacity with the fraction', () => {
    const a = actions()
    const submenu = labelled(buildTrayMenu(state({ opacity: 0.7 }), a), 'Opacity')
      .submenu as Electron.MenuItemConstructorOptions[]

    expect(submenu.map((item) => item.label)).toEqual(
      OPACITY_STEPS.map((step) => `${Math.round(step * 100)}%`)
    )
    expect(submenu.filter((item) => item.checked).map((item) => item.label)).toEqual(['70%'])
    ;(submenu[2].click as () => void)()
    expect(a.setOpacity).toHaveBeenCalledWith(0.8)
  })

  test('ticks the nearest opacity step for a value between steps', () => {
    const submenu = labelled(buildTrayMenu(state({ opacity: 0.74 }), actions()), 'Opacity')
      .submenu as Electron.MenuItemConstructorOptions[]

    expect(submenu.filter((item) => item.checked).map((item) => item.label)).toEqual(['70%'])
  })

  test('folder and data items call their actions', () => {
    const a = actions()
    const menu = buildTrayMenu(state(), a)

    ;(labelled(menu, 'Journal folder').click as () => void)()
    ;(labelled(menu, 'Rules export folder').click as () => void)()
    ;(labelled(menu, 'Open data folder').click as () => void)()

    expect(a.chooseJournalFolder).toHaveBeenCalledTimes(1)
    expect(a.chooseRulesFolder).toHaveBeenCalledTimes(1)
    expect(a.openDataFolder).toHaveBeenCalledTimes(1)
  })

  test('has a Game plugin submenu: the status lines (disabled), then install or update, remove and choose folder', () => {
    const a = actions()
    const submenu = labelled(buildTrayMenu(state(), a), 'Game plugin')
      .submenu as Electron.MenuItemConstructorOptions[]

    const statusLines = submenu.slice(0, 3)
    expect(statusLines.map((item) => item.label)).toEqual([
      'Game: D:\\Gloomhaven',
      'BepInEx 5.4.23.6',
      'GhCoach plugin 0.2.0'
    ])
    expect(statusLines.every((item) => item.enabled === false)).toBe(true)

    const actionItems = submenu.filter((item) => item.click !== undefined)
    expect(actionItems.map((item) => item.label)).toEqual([
      'Install or update plugin',
      'Remove plugin…',
      'Choose game folder…'
    ])
    for (const item of actionItems) (item.click as () => void)()
    expect(a.installGamePlugin).toHaveBeenCalledTimes(1)
    expect(a.removeGamePlugin).toHaveBeenCalledTimes(1)
    expect(a.chooseGameFolder).toHaveBeenCalledTimes(1)
  })

  function cardsShared(
    overrides: Partial<TrayMenuState>,
    a: TrayMenuActions = actions()
  ): Electron.MenuItemConstructorOptions[] {
    const gamePlugin = labelled(buildTrayMenu(state(overrides), a), 'Game plugin')
      .submenu as Electron.MenuItemConstructorOptions[]
    return labelled(gamePlugin, 'Cards shared').submenu as Electron.MenuItemConstructorOptions[]
  }

  test('Cards shared offers yours, everyone’s and nobody’s as one choice, with the saved one ticked', () => {
    const choices = cardsShared({ cardSharing: 'all' })

    expect(choices.map((item) => [item.label, item.type, item.checked])).toEqual([
      ['Yours', 'radio', false],
      ['Everyone’s', 'radio', true],
      ['Nobody’s', 'radio', false]
    ])
    expect(choices.every((item) => item.enabled === true)).toBe(true)
  })

  test('a choice under Cards shared tells the app which one', () => {
    const a = actions()
    const choices = cardsShared({}, a)

    ;(choices[1].click as () => void)()
    ;(choices[2].click as () => void)()

    expect(vi.mocked(a.setCardSharing).mock.calls).toEqual([['all'], ['none']])
  })

  test('while the plugin’s folder is not known the choices are disabled and the menu says why', () => {
    const choices = cardsShared({ canChooseSharing: false })

    expect(choices.slice(0, 3).every((item) => item.enabled === false)).toBe(true)
    const hint = choices[choices.length - 1]
    expect(hint.label).toContain('install it first')
    expect(hint.enabled).toBe(false)
  })

  test('shows text from outside safely in the Game plugin menu: & is doubled, a long line is cut', () => {
    const submenu = labelled(
      buildTrayMenu(
        state({ gamePluginLines: ['Game: D:\\Games & More\\Gloomhaven', `X${'y'.repeat(500)}`] }),
        actions()
      ),
      'Game plugin'
    ).submenu as Electron.MenuItemConstructorOptions[]

    expect(submenu[0].label).toBe('Game: D:\\Games && More\\Gloomhaven')
    expect(submenu[1].label?.length).toBeLessThanOrEqual(120)
    expect(submenu[1].label?.endsWith('…')).toBe(true)
  })

  test('keeps Quit last', () => {
    const menu = buildTrayMenu(state(), actions())

    expect(menu[menu.length - 1].label).toBe('Quit')
  })
})
