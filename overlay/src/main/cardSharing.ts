import { join } from 'node:path'
import { cardSharingSchema, DEFAULT_CARD_SHARING, type CardSharing } from '../shared/cardSharing'
import type { FileOps } from './fileOps'

/** The file the plugin watches (`SharingFile.FileName` in `src/GhCoach.Contracts`), inside the plugin's own folder. */
export const SHARING_FILE_NAME = 'sharing.json'

/** The file's text. The plugin reads one key, `cardSharing`, so nothing else belongs in it. */
export function sharingFileText(mode: CardSharing): string {
  return `${JSON.stringify({ cardSharing: mode })}\n`
}

/** The mode a `sharing.json` says, read as the plugin reads it (any case, spaces allowed); null when it says none. */
export function readSharingMode(text: string): CardSharing | null {
  const match = /"cardSharing"\s*:\s*"([^"]*)"/.exec(text)
  const parsed = cardSharingSchema.safeParse(match?.[1]?.trim().toLowerCase())
  return parsed.success ? parsed.data : null
}

/** Writes the file whole or not at all (a temp file, then a rename), so the plugin never reads half of it. */
export async function writeSharingFile(
  files: FileOps,
  folder: string,
  mode: CardSharing
): Promise<void> {
  const target = join(folder, SHARING_FILE_NAME)
  const temp = `${target}.tmp`
  await files.ensureDirectory(folder)
  await files.writeText(temp, sharingFileText(mode))
  await files.rename(temp, target)
}

export interface CardSharingDeps {
  files: FileOps
  /** The plugin's folder (`<game>\BepInEx\GhCoach`); null while the game folder or the plugin isn't known. */
  folder(): string | null
  /** The saved choice. */
  current(): CardSharing
  /** Saves the choice; rejects when it can't be saved. */
  save(mode: CardSharing): Promise<void>
  log(message: string): void
  /** The choice changed, so the tray should show it. */
  onChange(): void
}

export interface CardSharingController {
  /** The mode the user chose (what the plugin is told), `yours` until they choose. */
  readonly mode: CardSharing
  /** The plugin's folder is known, so a choice can reach the plugin. */
  readonly canChoose: boolean
  /** Tells the plugin and saves the choice; false when it could not (the choice then stays as it was). */
  choose(mode: CardSharing): Promise<boolean>
  /**
   * Puts the plugin's file right with the saved choice, for a plugin installed after the choice was made or a file edited by hand. Nothing
   * is written for the default with no file there: the plugin's own setting rules until the user chooses.
   */
  sync(): Promise<void>
}

export function createCardSharing(deps: CardSharingDeps): CardSharingController {
  return {
    get mode() {
      return deps.current()
    },

    get canChoose() {
      return deps.folder() !== null
    },

    async choose(mode) {
      const folder = deps.folder()
      if (folder === null) {
        deps.log(
          'Cards shared: the game plugin’s folder is not known yet, so the choice was not made.'
        )
        return false
      }
      const previous = deps.current()
      try {
        await writeSharingFile(deps.files, folder, mode)
      } catch (error) {
        deps.log(
          `Cards shared: ${sharingFileText(mode).trim()} could not be written: ${messageOf(error)}`
        )
        return false
      }
      try {
        await deps.save(mode)
      } catch (error) {
        deps.log(`Cards shared: the choice could not be saved: ${messageOf(error)}`)
        // The plugin must not keep a choice the overlay forgot.
        await writeSharingFile(deps.files, folder, previous).catch(() => undefined)
        return false
      }
      deps.onChange()
      return true
    },

    async sync() {
      const folder = deps.folder()
      if (folder === null) return
      const mode = deps.current()
      try {
        const present = await deps.files.readText(join(folder, SHARING_FILE_NAME))
        if (present === null ? mode === DEFAULT_CARD_SHARING : readSharingMode(present) === mode)
          return
        await writeSharingFile(deps.files, folder, mode)
      } catch (error) {
        deps.log(`Cards shared: the plugin’s file could not be put right: ${messageOf(error)}`)
      }
    }
  }
}

function messageOf(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}
