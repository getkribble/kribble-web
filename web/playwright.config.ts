import { defineConfig } from '@playwright/test'

// Tests the output of `node build.mjs` in dist, with a new Postgres in a container, and the installed
// Edge or Chrome.
export default defineConfig({
  testDir: 'e2e',
  globalSetup: './e2e/server.ts',
  timeout: 45_000,
  workers: 4,
  fullyParallel: true,
  reporter: 'list',
  use: {
    baseURL: 'http://localhost:5091',
    channel: process.env.BROWSER_CHANNEL ?? (process.platform === 'win32' ? 'msedge' : 'chrome'),
    viewport: { width: 1360, height: 900 },
    actionTimeout: 8_000,
    screenshot: 'only-on-failure',
    permissions: ['clipboard-read', 'clipboard-write'],
  },
})
