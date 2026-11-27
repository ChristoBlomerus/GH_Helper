import type { ModDialogs } from './modFlow'

/** The part of Electron's `dialog` used here, so tests don't need Electron. */
export interface DialogLike {
  showMessageBox(options: {
    type: 'info' | 'question' | 'warning'
    title: string
    message: string
    detail?: string
    buttons: string[]
    defaultId: number
    cancelId: number
    noLink: boolean
  }): Promise<{ response: number }>
  showOpenDialog(options: {
    title: string
    defaultPath?: string
    properties: ['openDirectory']
  }): Promise<{ canceled: boolean; filePaths: string[] }>
}

const TITLE = 'GhCoach'

/** The dialogs of the game-plugin flow, as plain Electron message boxes. The overlay never has focus, so none of them is modal to it. */
export function createModDialogs(dialog: DialogLike): ModDialogs {
  async function ask(
    message: string,
    buttons: string[],
    detail?: string,
    type: 'info' | 'question' | 'warning' = 'question',
    defaultId = 0
  ): Promise<number> {
    const { response } = await dialog.showMessageBox({
      type,
      title: TITLE,
      message,
      detail,
      buttons,
      defaultId,
      cancelId: buttons.length - 1,
      noLink: true
    })
    // Closing the box with Escape or the window button answers with the cancel button; anything out of range counts as it too.
    return response >= 0 && response < buttons.length ? response : buttons.length - 1
  }

  return {
    async offerInstall(offer) {
      const verb = offer.action === 'install' ? 'Install' : 'Update'
      const what =
        offer.action === 'install'
          ? `This adds the GhCoach plugin ${offer.bundledVersion} to the game (and BepInEx, the plugin loader, if it is missing). Nothing else in the game is changed.`
          : `This replaces the GhCoach plugin ${offer.installedVersion ?? '(unknown version)'} with ${offer.bundledVersion}. BepInEx and other plugins are left as they are.`
      const choice = await ask(
        `${verb} the GhCoach plugin for Gloomhaven?`,
        [verb, 'Choose another folder…', 'Later'],
        `Game folder: ${offer.gameDir}\n\n${what}`
      )
      return choice === 0 ? 'install' : choice === 1 ? 'other-folder' : 'later'
    },

    async offerFolder(message) {
      const choice = await ask(
        'GhCoach could not find Gloomhaven.',
        ['Choose folder…', 'Later'],
        `${message}\n\nChoose the Gloomhaven folder (the one with GH.exe) to set up the plugin.`,
        'warning'
      )
      return choice === 0 ? 'choose-folder' : 'later'
    },

    async tell(message) {
      await ask(message, ['OK'], undefined, 'info')
    },

    async confirmRemove(gameDir) {
      const choice = await ask(
        'Remove the GhCoach plugin from Gloomhaven?',
        ['Remove', 'Cancel'],
        `Game folder: ${gameDir}\n\nYour journals stay where they are. Only the plugin (and BepInEx, if GhCoach added it) is removed.`,
        'question',
        1 // Cancel is the default: pressing Enter must never remove anything
      )
      return choice === 0
    },

    async chooseGameFolder(current) {
      const picked = await dialog.showOpenDialog({
        title: 'Choose the Gloomhaven folder (the one with GH.exe)',
        defaultPath: current ?? undefined,
        properties: ['openDirectory']
      })
      return picked.canceled || picked.filePaths[0] === undefined ? null : picked.filePaths[0]
    }
  }
}
