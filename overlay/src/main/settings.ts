import { dirname } from 'node:path'
import { z } from 'zod'
import { cardSharingSchema, DEFAULT_CARD_SHARING } from '../shared/cardSharing'
import type { FileOps } from './fileOps'
import { fileStamp } from './fileStamp'

const hotkey = z.string().min(1).max(60)
/**
 * A folder the host is given on its command line: a drive path (`D:\x`) or a network share (`\\server\x`), never a relative path
 * or anything that could pass for an option. Folders picked in the dialog always fit.
 */
export const FOLDER_PATTERN = /^([A-Za-z]:[\\/]|\\\\[^\\/])/
/** A folder on a local drive: the game folder must be one (the host refuses network and device paths for it). */
export const DRIVE_FOLDER_PATTERN = /^[A-Za-z]:[\\/]/
const folder = z.string().max(32_767).regex(FOLDER_PATTERN)
const driveFolder = z.string().max(32_767).regex(DRIVE_FOLDER_PATTERN)

/**
 * `settings.json` in the data folder (docs/phase-1-plan.md §3.3). Every field falls back to its default on its own when it is missing or
 * wrong, so one bad value never loses the rest; only a file that isn't a version-1 settings object at all counts as corrupt.
 */
const settingsSchema = z.object({
  v: z.literal(1),
  /** The folder the plugin writes journals to; null until the user picks one. */
  journalDir: folder.nullable().catch(null),
  /** The game's `ModdingExport` folder; null means the host's default. */
  rulesDir: folder.nullable().catch(null),
  /** The Gloomhaven folder (with `GH.exe`) the user chose when Steam did not lead the host to it; null means find it through Steam. */
  gameDir: driveFolder.nullable().catch(null),
  /** The "export the game's YML once" hint has been shown, so it is not repeated at every start. */
  exportHintShown: z.boolean().catch(false),
  ruleset: z.enum(['campaign', 'guildmaster']).catch('campaign'),
  /** Whose cards the plugin lists (docs/phase-4-plan.md §4c); the overlay writes it to the plugin's `sharing.json` when it is chosen. */
  cardSharing: cardSharingSchema.catch(DEFAULT_CARD_SHARING),
  /** The display the overlay covers; null means the primary one. */
  displayId: z.number().int().nullable().catch(null),
  opacity: z.number().min(0.3).max(1).catch(1),
  hotkeys: z
    .object({
      toggle: hotkey.catch('F9'),
      edit: hotkey.catch('Shift+F9'),
      ask: hotkey.catch('F10')
    })
    .catch({ toggle: 'F9', edit: 'Shift+F9', ask: 'F10' })
})

export type Settings = z.infer<typeof settingsSchema>

export const DEFAULT_SETTINGS: Settings = {
  v: 1,
  journalDir: null,
  rulesDir: null,
  gameDir: null,
  exportHintShown: false,
  ruleset: 'campaign',
  cardSharing: DEFAULT_CARD_SHARING,
  displayId: null,
  opacity: 1,
  hotkeys: { toggle: 'F9', edit: 'Shift+F9', ask: 'F10' }
}

export interface ParsedSettings {
  settings: Settings
  /** The text wasn't a version-1 settings object, so the defaults were used. */
  corrupt: boolean
}

export function parseSettings(text: string): ParsedSettings {
  let value: unknown
  try {
    value = JSON.parse(text)
  } catch {
    return { settings: DEFAULT_SETTINGS, corrupt: true }
  }
  if (typeof value !== 'object' || value === null || (value as { v?: unknown }).v !== 1) {
    return { settings: DEFAULT_SETTINGS, corrupt: true }
  }
  return { settings: settingsSchema.parse(value), corrupt: false }
}

export interface SettingsStore {
  /** The settings as last loaded or saved (the defaults before `load`). */
  readonly current: Settings
  load(): Promise<Settings>
  /** Saves `current` with the changes applied; rejects, leaving `current` as it was, if the change is invalid or the write fails. */
  update(patch: Partial<Omit<Settings, 'v'>>): Promise<Settings>
}

export function createSettingsStore(files: FileOps, path: string, now: () => Date): SettingsStore {
  let current = DEFAULT_SETTINGS
  let queue: Promise<unknown> = Promise.resolve()

  return {
    get current() {
      return current
    },

    async load() {
      const text = await files.readText(path)
      if (text === null) {
        current = DEFAULT_SETTINGS
        return current
      }
      const parsed = parseSettings(text)
      if (parsed.corrupt) await files.rename(path, `${path}.corrupt-${fileStamp(now())}`)
      current = parsed.settings
      return current
    },

    // Updates run one at a time, each merging into the settings the one before it left: two started together (say a display
    // change and an opacity change) would otherwise both merge into the same old settings, so one change would be lost, and
    // they would write the same temp file at once.
    update(patch) {
      const run = queue.then(() => apply(patch))
      queue = run.catch(() => undefined)
      return run
    }
  }

  async function apply(patch: Partial<Omit<Settings, 'v'>>): Promise<Settings> {
    const merged = { ...current, ...patch }
    const next = settingsSchema.parse(merged)
    const rejected = Object.keys(merged).filter(
      (key) =>
        JSON.stringify(merged[key as keyof Settings]) !==
        JSON.stringify(next[key as keyof Settings])
    )
    if (rejected.length > 0) throw new Error(`Invalid setting: ${rejected.join(', ')}`)

    await files.ensureDirectory(dirname(path))
    const temp = `${path}.tmp`
    await files.writeText(temp, `${JSON.stringify(next, null, 2)}\n`)
    await files.rename(temp, path) // a crash leaves the old file or the new one, never half of one
    current = next
    return current
  }
}
