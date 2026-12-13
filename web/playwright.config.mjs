import { defineConfig } from '@playwright/test'
import { fileURLToPath } from 'node:url'

// The CI runner composites the atlas and large dialogs in software. Allow
// browser actions to finish without retrying state-changing tests.
const ci = !!process.env.CI

export default defineConfig({
  testDir: './tests',
  workers: 1,
  timeout: ci ? 60_000 : 30_000,
  expect: { timeout: ci ? 15_000 : 5_000 },
  use: {
    baseURL: 'http://127.0.0.1:5071',
    storageState: fileURLToPath(new URL('../.local/browser-auth.json', import.meta.url)),
    actionTimeout: ci ? 20_000 : 8_000,
    channel: process.env.WORLDSIM_BROWSER_CHANNEL || undefined,
    launchOptions: { args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] },
  },
  globalSetup: './tests/start-server.mjs',
})
