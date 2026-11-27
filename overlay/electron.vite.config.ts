import { resolve } from 'path'
import { defineConfig } from 'electron-vite'
import react from '@vitejs/plugin-react'

// The dev server injects inline styles (hot reload) and talks to the page over a WebSocket; the production CSP forbids both.
const DEV_CSP =
  "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self' ws://localhost:*"

export default defineConfig({
  main: {},
  preload: {},
  renderer: {
    resolve: {
      alias: {
        '@renderer': resolve('src/renderer/src')
      }
    },
    plugins: [
      react(),
      {
        name: 'ghcoach-dev-csp',
        apply: 'serve',
        transformIndexHtml: (html) =>
          html.replace(/content="default-src[^"]*"/, `content="${DEV_CSP}"`)
      }
    ]
  }
})
