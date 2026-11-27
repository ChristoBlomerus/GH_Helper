import { appendFile, mkdir, readFile, rename, stat, writeFile } from 'node:fs/promises'

/**
 * The few file operations the main process needs, behind an interface so the logic that uses them (settings, logs) is tested with an
 * in-memory fake and no real disk.
 */
export interface FileOps {
  /** The file's text, or null when it doesn't exist. Any other failure throws. */
  readText(path: string): Promise<string | null>
  writeText(path: string, text: string): Promise<void>
  appendText(path: string, text: string): Promise<void>
  /** Moves a file, replacing the target if there is one. */
  rename(from: string, to: string): Promise<void>
  ensureDirectory(path: string): Promise<void>
  /** The file's size in bytes, or 0 when it doesn't exist. */
  size(path: string): Promise<number>
}

function isMissing(error: unknown): boolean {
  return error instanceof Error && (error as NodeJS.ErrnoException).code === 'ENOENT'
}

export const nodeFileOps: FileOps = {
  async readText(path) {
    try {
      return await readFile(path, 'utf8')
    } catch (error) {
      if (isMissing(error)) return null
      throw error
    }
  },
  writeText: (path, text) => writeFile(path, text, 'utf8'),
  appendText: (path, text) => appendFile(path, text, 'utf8'),
  rename,
  async ensureDirectory(path) {
    await mkdir(path, { recursive: true })
  },
  async size(path) {
    try {
      return (await stat(path)).size
    } catch (error) {
      if (isMissing(error)) return 0
      throw error
    }
  }
}
