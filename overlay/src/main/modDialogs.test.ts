// @vitest-environment node
import { describe, expect, test, vi } from 'vitest'
import { createModDialogs, type DialogLike } from './modDialogs'

function rig(
  response = 0,
  picked: { canceled: boolean; filePaths: string[] } = { canceled: true, filePaths: [] }
): { dialogs: ReturnType<typeof createModDialogs>; dialog: DialogLike } {
  const dialog: DialogLike = {
    showMessageBox: vi.fn(async () => ({ response })),
    showOpenDialog: vi.fn(async () => picked)
  }
  return { dialogs: createModDialogs(dialog), dialog }
}

const options = (
  dialog: DialogLike
): { buttons: string[]; message: string; detail?: string; defaultId: number } =>
  (dialog.showMessageBox as ReturnType<typeof vi.fn>).mock.calls[0][0]

const OFFER = {
  kind: 'offer',
  action: 'install',
  gameDir: 'D:\\Steam\\steamapps\\common\\Gloomhaven',
  installedVersion: null,
  bundledVersion: '0.2.0'
} as const

describe('offerInstall', () => {
  test('shows the game folder and what will be added, with Install, Choose another folder… and Later', async () => {
    const { dialogs, dialog } = rig()

    await dialogs.offerInstall(OFFER)

    const shown = options(dialog)
    expect(shown.buttons).toEqual(['Install', 'Choose another folder…', 'Later'])
    expect(`${shown.message}\n${shown.detail}`).toContain(OFFER.gameDir)
    expect(`${shown.message}\n${shown.detail}`).toContain('0.2.0')
  })

  test('says Update and both versions for an older plugin', async () => {
    const { dialogs, dialog } = rig()

    await dialogs.offerInstall({ ...OFFER, action: 'update', installedVersion: '0.1.0' })

    const shown = options(dialog)
    expect(shown.buttons[0]).toBe('Update')
    expect(`${shown.message}\n${shown.detail}`).toContain('0.1.0')
  })

  test.each([
    [0, 'install'],
    [1, 'other-folder'],
    [2, 'later']
  ])('button %i means %s', async (response, expected) => {
    const { dialogs } = rig(response)

    expect(await dialogs.offerInstall(OFFER)).toBe(expected)
  })

  test('closing the dialog means Later', async () => {
    const { dialogs } = rig(-1)

    expect(await dialogs.offerInstall(OFFER)).toBe('later')
  })
})

describe('offerFolder', () => {
  test('shows why, and Choose folder… or Later', async () => {
    const { dialogs, dialog } = rig(0)

    expect(await dialogs.offerFolder('Not through Steam.')).toBe('choose-folder')

    expect(options(dialog).detail).toContain('Not through Steam.')
    expect(options(dialog).buttons).toEqual(['Choose folder…', 'Later'])
  })

  test('Later and closing the dialog both mean later', async () => {
    expect(await rig(1).dialogs.offerFolder('x')).toBe('later')
    expect(await rig(-1).dialogs.offerFolder('x')).toBe('later')
  })
})

describe('tell and confirmRemove', () => {
  test('tell shows the text with one OK button', async () => {
    const { dialogs, dialog } = rig()

    await dialogs.tell('Installed.')

    expect(options(dialog)).toMatchObject({ message: 'Installed.', buttons: ['OK'] })
  })

  test('confirmRemove names the folder, says journals are kept, and is true only for Remove', async () => {
    const yes = rig(0)
    expect(await yes.dialogs.confirmRemove('D:\\Gloomhaven')).toBe(true)
    expect(`${options(yes.dialog).message}\n${options(yes.dialog).detail}`).toContain(
      'D:\\Gloomhaven'
    )
    expect(options(yes.dialog).detail).toMatch(/journals/i)
    // Enter must never remove anything: Cancel is the default button.
    expect(options(yes.dialog).buttons).toEqual(['Remove', 'Cancel'])
    expect(options(yes.dialog).defaultId).toBe(1)

    expect(await rig(1).dialogs.confirmRemove('D:\\Gloomhaven')).toBe(false)
    expect(await rig(-1).dialogs.confirmRemove('D:\\Gloomhaven')).toBe(false)
  })
})

describe('chooseGameFolder', () => {
  test('gives the folder picked, starting from the current one', async () => {
    const { dialogs, dialog } = rig(0, { canceled: false, filePaths: ['E:\\Games\\Gloomhaven'] })

    expect(await dialogs.chooseGameFolder('D:\\Old')).toBe('E:\\Games\\Gloomhaven')

    expect(dialog.showOpenDialog).toHaveBeenCalledWith(
      expect.objectContaining({ defaultPath: 'D:\\Old', properties: ['openDirectory'] })
    )
  })

  test('gives null when cancelled', async () => {
    expect(await rig().dialogs.chooseGameFolder(null)).toBeNull()
  })
})
