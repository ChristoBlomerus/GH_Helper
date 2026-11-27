import { defineConfig } from '@playwright/test'

// End-to-end tests launch the built app (`npm run build` first; `npm run e2e` does both).
export default defineConfig({
  testDir: 'e2e',
  timeout: 30_000,
  workers: 1, // one Electron app at a time: they share the single-instance lock and the global hotkeys
  reporter: 'list'
})
