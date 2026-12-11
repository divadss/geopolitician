import { defineConfig } from '@playwright/test'
import { fileURLToPath } from 'node:url'

export default defineConfig({
  testDir: './tests',
  workers: 1,
  use: {
    baseURL: 'http://127.0.0.1:5071',
    storageState: fileURLToPath(new URL('../.local/browser-auth.json', import.meta.url)),
    actionTimeout: 8000,
    channel: process.env.WORLDSIM_BROWSER_CHANNEL || undefined,
    launchOptions: { args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] },
  },
  globalSetup: './tests/start-server.mjs',
})
