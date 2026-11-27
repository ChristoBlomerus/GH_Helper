import react from '@vitejs/plugin-react'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vitest/config'

// Unit and component tests only. End-to-end tests live in e2e/ and run with Playwright.
// Main-process tests opt out of jsdom with a `// @vitest-environment node` comment on their first line.
export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: { '@renderer': fileURLToPath(new URL('./src/renderer/src', import.meta.url)) }
  },
  test: {
    environment: 'jsdom',
    globals: true,
    include: ['src/**/*.test.{ts,tsx}'],
    setupFiles: ['src/renderer/src/test/setup.ts'],
    coverage: {
      provider: 'v8',
      include: ['src/**/*.{ts,tsx}'],
      exclude: [
        'src/**/*.test.{ts,tsx}',
        'src/**/*.d.ts',
        'src/renderer/src/test/**',
        'src/renderer/src/main.tsx',
        // Thin Electron wiring around tested pure modules; it needs a real Electron, so Playwright covers it (milestone M3).
        'src/main/index.ts',
        'src/main/overlayWindow.ts',
        'src/preload/index.ts'
      ],
      reporter: ['text-summary', 'lcov']
    }
  }
})
