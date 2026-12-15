// After building web and the Release server, run from web with node tests/bench-workers.mjs.
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { stripTypeScriptTypes } from 'node:module'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { chromium } from '@playwright/test'
import startServer from './start-server.mjs'

const baseURL = 'http://127.0.0.1:5097'
const storageState = join(tmpdir(), 'workers-' + randomUUID() + '.json')
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
let browser
try {
  browser = await chromium.launch({ channel: process.env.WORLDSIM_BROWSER_CHANNEL || undefined,
    args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] })
  const context = await browser.newContext({ baseURL, storageState, viewport: { width: 1366, height: 768 } })
  const ui = []
  const workers = []
  for (const language of process.argv.includes('--lab-only') ? [] : ['en', 'cs']) {
    const page = await context.newPage()
    page.on('worker', worker => workers.push(worker.url().startsWith('blob:') ? 'blob' : new URL(worker.url()).pathname))
    await page.addInitScript(language => {
      localStorage.setItem('geo.atlas.v1', JSON.stringify({ language, collapsed: false, reduced: true, tourDone: true }))
    }, language)
    for (let trial = 0; trial < 5; trial++) {
      await page.goto('/')
      await page.locator('.national-summary').first().waitFor({ state: 'attached' })
      const directory = page.waitForResponse(r => r.ok() && new URL(r.url()).pathname.endsWith('/rankings'))
      await page.locator('.rail-search').click()
      await (await directory).finished()
      const finder = page.locator('dialog[open] .finder')
      await finder.waitFor()
      await page.locator('dialog[open] .finder ~ [role=status]').waitFor({ state: 'hidden' })
      const times = await finder.evaluate(async input => {
        const frame = () => new Promise(resolve => requestAnimationFrame(resolve))
        await frame()
        await frame()
        const durations = []
        for (const query of ['p', 'pr', 'pra', 'prah', 'praha', 'brno', 'cz-10', 'airport', 'letiště', 'zzzx']) {
          const start = performance.now()
          input.value = query
          input.dispatchEvent(new Event('input', { bubbles: true }))
          // Vue schedules its DOM update on the microtask queue. Exclude paint and frame waits.
          await Promise.resolve()
          durations.push(performance.now() - start)
          if (query === 'praha' && !document.querySelector('.desk-row strong')) throw Error('Atlas search failed')
          await frame()
        }
        return durations
      })
      ui.push({ language, trial, times })
      console.error(language, trial + 1, 'first input (ms)', times[0].toFixed(2))
    }
    if (language === 'en') {
      await page.getByRole('button', { name: 'Close tools', exact: true }).click()
      await page.getByLabel('Explore country').selectOption('CZE')
      await page.getByRole('button', { name: 'Show on map' }).click()
      await page.locator('[data-army-region]').first().waitFor({ state: 'attached' })
      await page.locator('.maplibregl-ctrl-zoom-in').click()
      if (!page.workers().some(w => w.url().includes('tiles-worker')))
        await page.waitForEvent('worker', { predicate: w => w.url().includes('tiles-worker'), timeout: 8000 })
          .catch(() => console.error('No extra tile worker observed after zoom'))
    }
    await page.close()
  }

  // Serve the lab and the actual pure TypeScript functions only on this disposable browser context.
  const files = { 'worker-lab.mjs': './worker-lab.mjs', 'map-scale.js': '../src/map-scale.ts',
    'live-view.js': '../src/live-view.ts', 'place-labels.js': '../src/observer/place-labels.ts' }
  await context.route('**/worker-lab/**', async route => {
    const file = new URL(route.request().url()).pathname.split('/').pop()
    if (!file) return route.fulfill({ contentType: 'text/html', body: '<!doctype html><title>Worker benchmark</title>',
      headers: { 'Cross-Origin-Opener-Policy': 'same-origin', 'Cross-Origin-Embedder-Policy': 'require-corp' } })
    if (!Object.hasOwn(files, file)) return route.abort()
    const source = await readFile(new URL(files[file], import.meta.url), 'utf8')
    await route.fulfill({ contentType: 'text/javascript', headers: { 'Cross-Origin-Embedder-Policy': 'require-corp' },
      body: file.endsWith('.js') ? stripTypeScriptTypes(source) : source })
  })
  const lab = await context.newPage()
  lab.on('console', message => { if (message.type() === 'error') console.error(message.text()) })
  lab.on('requestfailed', request => console.error(request.url(), request.failure()))
  await lab.goto('/worker-lab/')
  const results = await lab.evaluate(() => import('./worker-lab.mjs').then(module => module.run()))
  console.log(JSON.stringify({ version: browser.version(), workers, ui, ...results }))
} finally {
  await browser?.close()
  await stop()
}
