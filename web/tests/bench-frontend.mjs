// Run from web after the production build and the Release server build.
import { randomUUID } from 'node:crypto'
import { readFile, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { parseArgs } from 'node:util'
import { chromium } from '@playwright/test'
import startServer from './start-server.mjs'

const { values } = parseArgs({ options: {
  advance: { type: 'boolean', default: false }, war: { type: 'boolean', default: false }, seconds: { type: 'string', default: '30' },
  output: { type: 'string' }, compare: { type: 'string' },
} })
const seconds = Number(values.seconds)
if (!Number.isInteger(seconds) || seconds < 1) throw Error('Expected a positive duration in seconds')
const baseURL = 'http://127.0.0.1:5098'
const storageState = join(tmpdir(), 'frontend-' + randomUUID() + '.json')
const path = '/api/v1/worlds/world-2000'
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] })
let browser

// Replay generated overlays on real projections. Only --advance issues commands.
async function warOverlay(page) {
  const regions = (await (await page.request.get('/maps/atlas.json')).json()).countries.flatMap(c => c.regions)
  // A full replay has its own version. Never mix generated data with
  // server patches, or trigger the client's missing-token fallback timer.
  await page.route(url => url.pathname === path + '/clock', async route => {
    const response = await route.fetch()
    await route.fulfill({ json: { ...await response.json(), paused: false } })
    await response.dispose()
  })
  let step = 0
  await page.route(url => url.pathname === path, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('fromView')
    url.searchParams.delete('since')
    const response = await route.fetch({ url: url.href })
    const world = await response.json()
    world.paused = false
    world.journeys = Array.from({ length: 240 }, (_, i) => {
      const a = regions[i * 11], b = regions[i * 11 + 1]
      const c = world.countries[i % world.countries.length]
      return { id: 'trip-' + i, countryId: c.id, country: c.name, personnel: 2000, purpose: 'Deployment',
        branch: ['Army', 'Air', 'Navy'][i % 3], path: [a, b], destination: b, legIndex: 0,
        legProgress: ((step + i) % 20) / 20, reroutes: 0, mode: 'road' }
    })
    world.battleMarkers = Array.from({ length: 60 }, (_, i) => {
      const id = 'battle-' + i, status = 'Active'
      return { id, status, territory: regions[i * 43], count: 1, battles: [{ id, status, war: 'Exercise' }] }
    })
    step++
    await route.fulfill({ json: world, headers: { 'X-View': response.headers()['x-view'] } })
    await response.dispose()
  })
}

function percentile(samples, p) {
  const sorted = [...samples].sort((a,b) => a - b)
  return Math.round(sorted[Math.ceil(sorted.length * p) - 1] * 10) / 10
}
try {
  browser = await chromium.launch({ channel: process.env.WORLDSIM_BROWSER_CHANNEL || undefined,
    args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] })
  const page = await browser.newPage({ baseURL, storageState, viewport: { width: 1366, height: 768 } })
  const errors = []
  page.on('console', message => { if (message.type() === 'error') console.error(message.text().slice(0, 180)) })
  page.on('pageerror', e => errors.push(e.message))
  if (values.war) await warOverlay(page)
  const client = await page.context().newCDPSession(page)
  async function memory() {
    await client.send('HeapProfiler.collectGarbage')
    const { usedSize } = await client.send('Runtime.getHeapUsage')
    return { heapMiB: Math.round(usedSize / 104857.6) / 10, nodes: await page.locator('*').count() }
  }
  await page.addInitScript(war => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs', tourDone: true, saver: false }))
    window.longTasks = 0
    new PerformanceObserver(entries => { window.longTasks += entries.getEntries().length }).observe({ type: 'longtask' })
    new MutationObserver((_, watcher) => {
      // Dense journey and battle overlays can legitimately displace all national badges.
      if (document.querySelector(war ? '.journey-marker' : '.national-summary')) {
        window.badgesAt = performance.now()
        watcher.disconnect()
      }
    }).observe(document, { childList: true, subtree: true })
  }, values.war)
  await page.goto('/')
  await page.waitForFunction(() => window.badgesAt, null, { timeout: 45000 }).catch(async error => {
    console.error(errors, (await page.locator('body').innerText()).slice(-460), await page.locator('.journey-marker').count())
    throw error
  })
  const startMs = await page.evaluate(() => Math.round(window.badgesAt))
  if (values.war) {
    await page.locator('.journey-marker').nth(239).waitFor({ state: 'attached' })
    await page.locator('.battle-marker').first().waitFor({ state: 'attached' })
  }
  const directory = page.waitForResponse(r => r.ok() && new URL(r.url()).pathname === path + '/rankings')
  await page.locator('.rail-search').click()
  await (await directory).finished()
  const finder = page.locator('dialog[open] .finder')
  await finder.waitFor()
  await page.locator('dialog[open] .finder ~ [role=status]').waitFor({ state: 'hidden' })
  await page.waitForTimeout(150)
  const searchMs = await finder.evaluate(async input => {
    const start = performance.now()
    input.value = 'praha'
    input.dispatchEvent(new Event('input', { bubbles: true }))
    await Promise.resolve()
    if (!document.querySelector('.desk-row strong')) throw Error('Search failed')
    return Math.round((performance.now() - start) * 10) / 10
  })
  await page.keyboard.press('Escape')
  const ids = ['CZE', 'USA', 'CHN', 'UGA', 'PLW']
  async function select(id) {
    return page.evaluate(async id => {
      const picker = document.querySelector('.country-picker')
      const previous = document.querySelector('.overview-indicators')
      const start = performance.now()
      picker.value = id
      picker.dispatchEvent(new Event('change', { bubbles: true }))
      await Promise.resolve()
      const sync = performance.now() - start
      await new Promise((resolve, reject) => {
        const observer = new MutationObserver(check)
        const timer = setTimeout(() => { observer.disconnect(); reject(Error('Missing detail ' + id)) }, 15000)
        function check() {
          const panel = document.querySelector('.overview-indicators')
          if (panel && panel !== previous && picker.value === id) {
            observer.disconnect()
            clearTimeout(timer)
            resolve()
          }
        }
        observer.observe(document.body, { childList: true, subtree: true })
        check()
      })
      const dom = performance.now() - start
      await new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))
      return { sync, dom, frames: performance.now() - start }
    }, id)
  }
  for (const id of ids) await select(id)
  const before = await memory()
  const heap = []
  let views = 0, days = 0
  page.on('request', request => { if (new URL(request.url()).pathname === path) views++ })
  const csrf = values.advance && (await (await page.request.get('/api/v1/session')).json()).csrfToken
  async function advance() {
    const clock = page.getByTestId('simulation-date')
    const previous = await clock.textContent()
    const result = await page.request.post(path + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrf }, data: { id: randomUUID(), kind: 'step' },
    })
    if (!result.ok()) throw Error('Day advance failed ' + result.status())
    await result.dispose()
    await page.waitForFunction(old => document.querySelector('[data-testid="simulation-date"]')?.textContent !== old, previous)
    days++
  }
  const samples = []
  await page.evaluate(() => {
    window.longTasks = 0
    window.intervals = []
    let previous = performance.now()
    const tick = () => {
      const now = performance.now()
      window.intervals.push(now - previous)
      previous = now
      window.tick = requestAnimationFrame(tick)
    }
    window.tick = requestAnimationFrame(tick)
  })
  const started = performance.now()
  do {
    samples.push(await select(ids[samples.length % ids.length]))
    await page.waitForTimeout(450)
    if (samples.length % ids.length === 0) {
      if (values.advance) await advance()
      const { usedSize } = await client.send('Runtime.getHeapUsage')
      heap.push(Math.round(usedSize / 104857.6) / 10)
    }
  } while (samples.length < 15 || performance.now() - started < seconds * 1000)
  const elapsed = (performance.now() - started) / 1000
  const requests = views
  const { longTasks, intervals } = await page.evaluate(() => {
    cancelAnimationFrame(window.tick)
    return { longTasks: window.longTasks, intervals: window.intervals }
  })
  const pacing = { frames: intervals.length, fps: +(intervals.length / elapsed).toFixed(1),
    p95Ms: percentile(intervals, 0.95), over50ms: intervals.filter(ms => ms > 50).length,
    over100ms: intervals.filter(ms => ms > 100).length, maxMs: percentile(intervals, 1) }
  // Compare the same open panel even when the time limit interrupts a cycle.
  if (samples.length % ids.length) await select(ids.at(-1))
  const after = await memory()
  if (errors.length) throw Error(errors.join('\n'))
  const metrics = {}
  for (const key of ['sync', 'dom', 'frames']) {
    const times = samples.map(s => s[key])
    for (const p of [50, 95]) metrics[key + 'P' + p] = percentile(times, p / 100)
  }
  if (values.war && !values.advance && requests !== samples.length) throw Error('Unexpected replay request count ' + requests)
  const result = { version: 2, advance: values.advance, days, requests, pacing, heap, browser: browser.version(), war: values.war, elapsed, switches: samples.length,
    startMs, searchMs, metrics, longTasks, before, after }
  console.log(JSON.stringify(result, null, 2))
  if (values.output) await writeFile(values.output, JSON.stringify(result, null, 2) + '\n')
  if (values.compare) {
    const baseline = JSON.parse(await readFile(values.compare, 'utf8'))
    if (baseline.version !== result.version || baseline.advance !== result.advance || baseline.war !== result.war || baseline.browser !== result.browser) throw Error('Different browser or workload')
    // Tail frame times vary significantly with software compositing. Surface
    // them for investigation without failing on a single outlier.
    if (metrics.framesP95 > baseline.metrics.framesP95 * 1.3 + 15)
      console.warn('Check framesP95', baseline.metrics.framesP95, '→', metrics.framesP95, 'ms')
    for (const key of ['syncP50', 'domP50', 'framesP50', 'domP95']) {
      const old = baseline.metrics[key]
      if (!Number.isFinite(old)) throw Error('Missing baseline ' + key)
      if (metrics[key] > old * 1.3 + 15) {
        console.error('Regression', key, old, '→', metrics[key], 'ms')
        process.exitCode = 1
      }
    }
  }
} finally {
  await browser?.close()
  await stop()
}
