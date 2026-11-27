import { dirname } from 'node:path'
import {
  EMPTY_LAYOUT_FILE,
  layoutFileSchema,
  parseLayoutFile,
  type LayoutFile
} from '../shared/layout'
import type { FileOps } from './fileOps'
import { fileStamp } from './fileStamp'

/** A change is written this long after the last one, so dragging a tile around doesn't write the file for every step. */
export const LAYOUT_SAVE_DELAY_MS = 500

export interface LayoutStore {
  /** The layouts as last loaded or accepted (empty before `load`). */
  readonly current: LayoutFile
  load(): Promise<LayoutFile>
  /** Keeps this layout and writes it soon. */
  set(file: LayoutFile): void
  /** For a layout sent by the page: kept only if it is a valid layout file; says whether it was. */
  accept(value: unknown): boolean
  /** Writes a change that is still waiting, now (used when quitting). */
  flush(): Promise<void>
}

/**
 * `layout.json` in the data folder (docs/phase-1-plan.md §3.3). Writes are debounced and atomic (a temp file, then a rename), so a
 * crash leaves the old file or the new one. A damaged file is moved aside and replaced by an empty layout; problems are reported,
 * never thrown, because a layout that can't be saved must not stop the overlay.
 */
export function createLayoutStore(
  files: FileOps,
  path: string,
  now: () => Date,
  report: (message: string) => void = () => {}
): LayoutStore {
  let current = EMPTY_LAYOUT_FILE
  let dirty = false
  let timer: ReturnType<typeof setTimeout> | null = null
  let queue: Promise<void> = Promise.resolve()
  // The file exists but could not be read (busy, no access): what is in memory is then only a guess, and writing it would
  // replace the real layouts. Nothing is written until a load succeeds.
  let loadFailed = false

  async function write(): Promise<void> {
    if (!dirty) return
    dirty = false
    if (loadFailed) {
      report(
        'The saved layouts could not be read, so changes to the layout are not saved this time.'
      )
      return
    }
    try {
      await files.ensureDirectory(dirname(path))
      const temp = `${path}.tmp`
      await files.writeText(temp, `${JSON.stringify(current, null, 2)}\n`)
      await files.rename(temp, path)
    } catch (error) {
      dirty = true // the next change or the flush at quit tries again
      report(`Could not save the layout: ${error instanceof Error ? error.message : String(error)}`)
    }
  }

  function enqueueWrite(): Promise<void> {
    queue = queue.then(write)
    return queue
  }

  function set(file: LayoutFile): void {
    current = file
    dirty = true
    if (timer !== null) clearTimeout(timer)
    timer = setTimeout(() => {
      timer = null
      void enqueueWrite()
    }, LAYOUT_SAVE_DELAY_MS)
  }

  return {
    get current() {
      return current
    },

    async load() {
      try {
        const text = await files.readText(path)
        if (text === null) {
          current = EMPTY_LAYOUT_FILE
        } else {
          const parsed = parseLayoutFile(text)
          if (parsed.corrupt) {
            await files.rename(path, `${path}.corrupt-${fileStamp(now())}`)
            report(
              'The layout file was damaged; it was moved aside and the default layout is used.'
            )
          }
          current = parsed.file
        }
        loadFailed = false
        return current
      } catch (error) {
        loadFailed = true
        throw error
      }
    },

    set,

    accept(value) {
      const parsed = layoutFileSchema.safeParse(value)
      if (!parsed.success) return false
      set(parsed.data)
      return true
    },

    flush() {
      if (timer !== null) {
        clearTimeout(timer)
        timer = null
      }
      return enqueueWrite()
    }
  }
}
