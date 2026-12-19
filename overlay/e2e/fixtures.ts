import { _electron as electron, test as base, type ElectronApplication } from '@playwright/test'
import { mkdtempSync, readFileSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import type { LayoutFile } from '../src/shared/layout'

const OVERLAY_DIR = join(__dirname, '..')
export const SYNTHETIC_JOURNAL = join(
  OVERLAY_DIR,
  '..',
  'tests',
  'fixtures',
  'journals',
  'synthetic.ndjson'
)

export interface LaunchOptions {
  /** Replaces GHCOACH_HOST_ARGS; the default replays the synthetic journal slowly enough to watch. */
  hostArgs?: string
  /** Sets GHCOACH_HOST_PATH, to run something other than the real host. */
  hostPath?: string
}

interface Fixtures {
  /** A fresh data folder (settings, sessions, logs), so a test never touches the real one. */
  userData: string
  launch: (options?: LaunchOptions) => Promise<ElectronApplication>
}

export const test = base.extend<Fixtures>({
  // The callback is called `provide`, not Playwright's usual `use`, which the React hooks lint rule mistakes for a hook.
  // eslint-disable-next-line no-empty-pattern
  userData: async ({}, provide) => {
    const folder = mkdtempSync(join(tmpdir(), 'ghcoach-e2e-'))
    await provide(folder)
    rmSync(folder, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 })
  },

  launch: async ({ userData }, provide) => {
    const apps: ElectronApplication[] = []
    await provide(async (options = {}) => {
      // VS Code's extension host sets ELECTRON_RUN_AS_NODE=1, which stops Electron from starting as an app.
      const env: Record<string, string> = Object.fromEntries(
        Object.entries(process.env).filter(
          (entry): entry is [string, string] =>
            entry[0] !== 'ELECTRON_RUN_AS_NODE' && entry[1] !== undefined
        )
      )
      env.GHCOACH_E2E = '1'
      env.GHCOACH_USER_DATA = userData
      env.GHCOACH_HOST_ARGS =
        options.hostArgs ??
        `replay --journal "${SYNTHETIC_JOURNAL}" --phase-delay-ms 150 --rules "${join(userData, 'no-rules')}"`
      if (options.hostPath) env.GHCOACH_HOST_PATH = options.hostPath
      const app = await electron.launch({ args: ['.'], cwd: OVERLAY_DIR, env })
      apps.push(app)
      return app
    })
    for (const app of apps) await app.close().catch(() => {}) // a test may already have closed it
  }
})

export { expect } from '@playwright/test'

/** The host's process id as the main process knows it (undefined while no host is running). */
export function hostPid(app: ElectronApplication): Promise<number | undefined> {
  return app.evaluate(() =>
    (
      globalThis as unknown as { __ghcoachE2E: { hostPid(): number | undefined } }
    ).__ghcoachE2E.hostPid()
  )
}

type E2EHook = {
  setMode(mode: 'view' | 'edit' | 'hidden'): void
  ask(): void
  resetLayout(): void
  gamePluginLines(): string[]
  setDisplayKey(key: string | null): void
  setDisplaySize(width: number, height: number): void
}

/** Switches the overlay mode, as the edit hotkey would (the tests cannot press a global hotkey). */
export function setMode(app: ElectronApplication, mode: 'view' | 'edit' | 'hidden'): Promise<void> {
  return app.evaluate((_electron, wanted) => {
    ;(globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.setMode(wanted)
  }, mode)
}

/** Asks "What should I do next?", as the ask hotkey would (the tests cannot press a global hotkey). */
export function ask(app: ElectronApplication): Promise<void> {
  return app.evaluate(() => {
    ;(globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.ask()
  })
}

/** Makes the overlay believe it is on a display with this layout key (null: its real one), standing in for a second monitor. */
export function setDisplayKey(app: ElectronApplication, key: string | null): Promise<void> {
  return app.evaluate((_electron, wanted) => {
    ;(globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.setDisplayKey(wanted)
  }, key)
}

/** Lays the tiles out as on a display of this size (its layout is kept under its own key), whatever the real display is. */
export function setDisplaySize(
  app: ElectronApplication,
  width: number,
  height: number
): Promise<void> {
  return app.evaluate(
    (_electron, size) => {
      ;(globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.setDisplaySize(
        size.width,
        size.height
      )
    },
    { width, height }
  )
}

/** Does what the tray's "Reset layout" item does (the tests cannot click a native tray menu). */
export function resetLayoutFromTray(app: ElectronApplication): Promise<void> {
  return app.evaluate(() => {
    ;(globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.resetLayout()
  })
}

/** The lines the tray shows under Game plugin right now. */
export function gamePluginLines(app: ElectronApplication): Promise<string[]> {
  return app.evaluate(() =>
    (globalThis as unknown as { __ghcoachE2E: E2EHook }).__ghcoachE2E.gamePluginLines()
  )
}

/** What `layout.json` in this data folder says right now, or null while there is none. */
export function readLayoutFile(userData: string): LayoutFile | null {
  try {
    return JSON.parse(readFileSync(join(userData, 'layout.json'), 'utf8')) as LayoutFile
  } catch {
    return null
  }
}

/** True while a process with this id exists. */
export function isAlive(pid: number): boolean {
  try {
    process.kill(pid, 0)
    return true
  } catch (error) {
    return (error as NodeJS.ErrnoException).code === 'EPERM'
  }
}
