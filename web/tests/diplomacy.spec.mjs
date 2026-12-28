import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import startServer from './start-server.mjs'
import { projectWorldPoint } from './map-fixture.mjs'

const world = '/api/v1/worlds/world-2000'
const use = { baseURL: 'http://127.0.0.1:5191', storageState: join(tmpdir(), 'diplomacy-' + randomUUID() + '.json') }
const view = (country, name, date = '') => world + '/security?territory=' + country + '&view=' + name + (date ? '&date=' + date : '')
let stop

test.use(use)
test.beforeAll(async ({ playwright }) => {
  test.setTimeout(120000)
  stop = await startServer({ projects: [{ use }] })
  const api = await playwright.request.newContext(use)
  try {
    const { csrfToken } = await (await api.get('/api/v1/session')).json()
    const advanced = await api.post(world + '/commands', { data: { id: randomUUID(), kind: 'month' },
      headers: { 'X-WorldSim-CSRF': csrfToken }, timeout: 60000 })
    expect(advanced.ok()).toBe(true)
  } finally { await api.dispose() }
})
test.afterAll(async () => { await stop?.() })
test.beforeEach(async ({ page }) => {
  test.setTimeout(90000)
  await page.setViewportSize({ width: 1440, height: 900 })
})
test.afterEach(async ({ page }) => { await page.unrouteAll({ behavior: 'wait' }) })

async function open(page, language = 'en') {
  await page.addInitScript(language => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ language, theme: 'light', reduced: true, tourDone: true }))
    localStorage.setItem('worldsim.map.world-2000', JSON.stringify({ showMilitary: true, showStations: true, showLogistics: true }))
  }, language)
  await page.goto('/')
  await page.locator('.country-picker').waitFor()
}

async function fromLayers(page, country) {
  await page.locator('.map-layers > summary').click()
  await page.getByRole('combobox', { name: /^(Country perspective|Pohled státu)$/ }).selectOption(country)
  await expect(page.locator('.briefing')).toBeVisible()
}

test('official reports, reality and the public record stay separate through a rewind', async ({ page, request }) => {
  const office = await (await request.get(view('CZE', 'diplomacy'))).json()
  const brief = await (await request.get(view('CZE', 'perspective'))).json()
  expect(office.office).toBeTruthy()
  expect(office.intelligence.assessments).toBeUndefined()
  expect(brief.countries).toBeUndefined()
  expect(brief.assessments.length).toBeGreaterThan(0)
  expect(brief.assessments.every(r => r.on <= brief.date && r.subject !== brief.countryId)).toBe(true)
  const target = brief.assessments.find(r => r.readiness != null)
  const calls = []
  page.on('request', req => {
    if (req.url().includes('/security?')) calls.push(new URL(req.url()).searchParams)
  })
  await open(page)
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  await expect(page.locator('.foreign-office')).toBeVisible()
  await page.getByRole('button', { name: /Country perspective · Intelligence map/ }).click()
  const panel = page.locator('.briefing')
  await expect(panel.locator('.sources b').nth(1)).toHaveText(String(brief.assessments.length))
  await panel.getByLabel('Assessed country').selectOption(target.subject)
  await expect(panel.locator('tr.emphasized td').first()).toHaveText(target.readiness + ' / 100')
  await expect(panel.locator('thead th').last()).toHaveText('Range')
  await expect(page.locator('.military-marker, .strategic-marker, .civic-marker')).toHaveCount(0)
  expect(calls.some(q => q.get('view') === 'comparison')).toBe(false)
  const actual = await (await request.get(view('CZE', 'comparison'))).json()
  const exact = actual.countries.find(row => row.subject === target.subject)
  expect(actual.assessments).toBeUndefined()
  await panel.getByRole('button', { name: 'Actual situation' }).click()
  await expect(panel.locator('thead th').last()).toHaveText('Actual')
  await expect(panel.locator('tr.emphasized td').last()).toHaveText(exact.readiness + ' / 100')
  const signed = n => (n < 0 ? '−' : n > 0 ? '+' : '') + Math.abs(n)
  await panel.getByRole('button', { name: 'Deviation' }).click()
  await expect(panel.locator('.delta b')).toHaveText(signed(target.readiness - exact.readiness))
  const observed = brief.assessments.find(item => item.personnel && actual.countries.some(a => a.subject === item.subject && a.personnel))
  const headcount = actual.countries.find(item => item.subject === observed.subject).personnel
  await panel.getByLabel('Map indicator').selectOption('personnel')
  await panel.getByLabel('Assessed country').selectOption(observed.subject)
  const delta = observed.personnel - headcount
  await expect(panel.locator('.delta b')).toHaveText(signed(Math.sign(delta) * Math.round(100 * Math.abs(delta) / headcount)) + ' %')
  await panel.getByRole('button', { name: 'All reports' }).click()
  const differences = await panel.locator('.list button span:last-child').allTextContents()
  const sizes = differences.map(value => Number(value.replace(/[^0-9]/g, '')))
  expect(sizes.length).toBeGreaterThan(1)
  expect(sizes).toEqual([...sizes].sort((a, b) => b - a))
  expect(calls.filter(q => q.get('view') === 'comparison')).toHaveLength(1)
  await panel.getByLabel('Assessed country').selectOption(target.subject)
  await panel.getByRole('button', { name: 'Country estimates' }).click()
  await expect(panel.locator('thead th').last()).toHaveText('Range')
  const before = await (await request.get(view('CZE', 'perspective', '2000-01-01'))).json()
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await expect.poll(() => calls.some(q => q.get('view') === 'perspective' && q.get('date') === before.date)).toBe(true)
  await expect(panel.locator('.sources b').nth(1)).toHaveText(String(before.assessments.length))
  await panel.getByLabel('Map indicator').selectOption('stability')
  await expect(panel).toContainText('No economic reports are available for this date.')
  await page.getByLabel('Saved snapshot').selectOption('')
  await expect(panel.locator('.sources b').nth(1)).toHaveText(String(brief.assessments.length))
  await page.keyboard.press('Escape')
  await expect(panel).toHaveCount(0)
  await expect(page.locator('.foreign-office')).toBeVisible()
  await expect(page.locator('.country-picker')).toHaveValue('CZE')
  expect(await page.evaluate(() => JSON.parse(localStorage.getItem('worldsim.map.world-2000')))).toMatchObject({
    showMilitary: true, showStations: true, showLogistics: true,
  })
})

test('mismatched and missing reports never fall back to objective values', async ({ page }) => {
  let wrong = true
  await page.route('**/security?*', async route => {
    const query = new URL(route.request().url()).searchParams
    if (query.get('view') !== 'perspective' || !wrong) return route.continue()
    const response = await route.fetch()
    const report = await response.json()
    await route.fulfill({ response, json: { ...report, revision: report.revision + 1 } })
  })
  await open(page)
  await fromLayers(page, 'CZE')
  const panel = page.locator('.briefing')
  await expect(panel.getByRole('alert')).toBeVisible()
  await expect(panel.locator('.list button')).toHaveCount(0)
  wrong = false
  await panel.getByRole('button', { name: 'Retry' }).click()
  const unknown = panel.locator('.subject optgroup[label="No assessment"] option:not([value=CZE])').first()
  await unknown.waitFor({ state: 'attached' })
  await panel.locator('.subject').selectOption(await unknown.getAttribute('value'))
  await expect(panel).toContainText('No current assessment')
  await expect(panel.locator('table')).toHaveCount(0)
  await panel.getByRole('button', { name: 'Deviation' }).click()
  await expect(panel.locator('.difference')).toBeVisible()
  await expect(panel.locator('.delta')).toHaveCount(0)
  await panel.getByRole('button', { name: 'Country estimates' }).click()
  await expect(panel.locator('table')).toHaveCount(0)
  // The same land hit that opens a profile on the political map must stay
  // within the observing cabinet's files. Tooltips must not reveal live data.
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const { x, y } = projectWorldPoint([-64, -35], bounds)
  await expect(async () => {
    await page.mouse.move(x + 2, y)
    await page.mouse.move(x, y)
    await expect(page.locator('.country-peek')).toContainText('Argentina', { timeout: 1000 })
  }).toPass({ timeout: 15000 })
  await expect(page.locator('.country-peek')).not.toContainText(/GDP|Population|Satisfaction|Political stability/)
  await page.mouse.click(x, y)
  await expect(panel.locator('.subject')).toHaveValue('ARG')
  await expect(page.locator('.foreign-office')).toHaveCount(0)
  await panel.getByLabel('Map indicator').selectOption('confidence')
  await panel.getByRole('button', { name: 'Actual situation' }).click()
  await expect(panel.getByLabel('Map indicator')).toHaveValue('readiness')
  await expect(panel.locator('thead th').last()).toHaveText('Actual')
  await panel.getByLabel('Observing country').selectOption('FRA')
  await expect(panel.getByRole('button', { name: 'Country estimates' })).toHaveAttribute('aria-pressed', 'true')
  await expect(panel.getByText('Actual', { exact: true })).toHaveCount(0)
  await panel.getByRole('button', { name: 'Return to regular map' }).click()
  await expect(page.locator('.map-layers > summary')).toBeVisible()
})

test('Czech mobile map can compare conflicting evidence and review a private commitment without overflow', async ({ page }) => {
  await page.route('**/security?*', async route => {
    const query = new URL(route.request().url()).searchParams
    if (query.get('view') === 'comparison') {
      const response = await route.fetch()
      const reality = await response.json()
      reality.countries = [{ subject: 'FRA', personnel: 0, readiness: 0, stability: null }]
      return route.fulfill({ response, json: reality })
    }
    if (query.get('view') !== 'perspective' || query.get('territory') !== 'CZE') return route.continue()
    const response = await route.fetch()
    const report = await response.json()
    report.assessments = [{ subject: 'FRA', on: '2000-01-02', confidence: 34, margin: .46,
      personnel: 365000, readiness: 29, stability: 50, signal: 'Routine', conflicting: true, sharedBy: 'ITA', alternateReadiness: 46 }]
    report.initiatives = [{ partner: 'FRA', opened: '2000-01-02', topic: 'Industrial supplies',
      review: { observedOn: '2000-01-01', confidence: 62, stability: 15, conflicting: false, trust: 45, reliability: 70,
        reason: 'Economic concerns prompted stricter terms.' } }]
    report.confidential = [{ partner: 'ARE', requested: true, topic: 'Industrial supplies', stage: 'In force', round: 2,
      offer: .65, opened: '2000-01-01', updated: report.date, reason: 'Both delegations accepted the terms.',
      terms: { reference: 100, duration: 12, safeguard: 'Standard terms', proposedBy: 'CZE', signedOn: report.date,
        private: true, months: 0, delay: 0, excused: 0 } }]
    await route.fulfill({ response, json: report })
  })
  await open(page, 'cs')
  await fromLayers(page, 'CZE')
  await page.setViewportSize({ width: 320, height: 700 })
  const panel = page.locator('.briefing')
  await panel.locator('.subject').selectOption('FRA')
  await expect(panel.locator('tr.emphasized td').first()).toHaveText('29 / 100')
  await expect(panel.locator('tr.caution td').first()).toHaveText('46 / 100')
  await expect(panel).toContainText('Sdílel spojenec')
  await panel.locator('.grounds summary').click()
  await expect(panel.locator('.grounds')).toContainText('Hospodářská stabilita 15 / 100')
  await expect(panel.locator('table')).toContainText('50 / 100')
  const overflow = () => panel.locator('.content').evaluate(el => el.scrollWidth - el.clientWidth)
  expect(await overflow()).toBeLessThanOrEqual(1)
  await panel.getByRole('button', { name: 'Odchylka' }).click()
  await expect(panel.locator('.delta b')).toHaveText('+29')
  await expect(panel.locator('.private-toggle')).toHaveCount(0)
  await panel.locator('.inputs select').last().selectOption('personnel')
  await expect(panel.locator('.delta')).toHaveCount(0)
  await expect(panel).toContainText('nelze odchylku spočítat')
  await expect(panel).not.toContainText(/Infinity|NaN/)
  expect(await overflow()).toBeLessThanOrEqual(1)
  await panel.getByRole('button', { name: 'Odhady státu' }).click()
  await panel.locator('.private-toggle').click()
  await expect(panel.locator('.subject')).toHaveCount(0)
  await panel.locator('.private-toggle').click()
  await expect(panel.locator('.subject')).toHaveValue('FRA')
  await panel.locator('.private-toggle').click()
  await panel.locator('.agreement > summary').click()
  await expect(panel.locator('.agreement')).toContainText('65 mil. USD')
  expect(await overflow()).toBeLessThanOrEqual(1)
  await panel.locator('.agreement .links button').click()
  await expect(panel.locator('.subject')).toHaveValue('ARE')
  await expect(panel).toContainText('Aktuální odhad chybí')
  const top = panel.locator('.topline')
  await expect(top.getByRole('button', { name: 'Najít na mapě' })).toBeVisible()
  await panel.getByRole('button', { name: 'Najít na mapě' }).click()
  await expect(panel.locator('.view-toggle')).toHaveAttribute('aria-expanded', 'false')
  await expect(top).toContainText('Spojené arabské emiráty')
  await expect(top).toContainText('Bez údajů')
  expect(await top.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await panel.locator('.view-toggle').click()
  await panel.locator('.inputs select').first().selectOption('ITA')
  await expect(panel.locator('.sources')).toBeVisible()
  await expect(panel.locator('.private-toggle')).toHaveCount(0)
})

test('public commitments show both offers, fulfilment, guarantees and long-term trust at narrow widths', async ({ page }) => {
  await page.route('**/security?*', async route => {
    const query = new URL(route.request().url()).searchParams
    if (query.get('view') !== 'diplomacy' || query.get('territory') !== 'CZE') return route.continue()
    const response = await route.fetch()
    const profile = await response.json()
    profile.office = {
      ...profile.office,
      agenda: ['FRA', 'ITA', 'BEL', 'GBR', 'DEU', 'CAN'].map(partner => ({
        partner, topic: 'Industrial supplies', stage: 'In force', requested: partner !== 'ITA', offer: .65, round: 3,
        opened: '2000-01-01', updated: profile.date, reason: 'The agreed minimum was not delivered.',
        terms: { reference: 100, duration: 12, safeguard: 'Verified delivery', proposedBy: partner,
          signedOn: '2000-01-01', months: 1, due: 65, received: 55, lastDelivery: 55, delay: 1, excused: 0,
          outcome: 'In arrears', previousOffer: { on: '2000-01-01', proposedBy: 'CZE', minimum: 90, duration: 18, safeguard: 'Standard terms' } },
      })),
      contacts: [{ partner: 'FRA', trust: 40, lastContact: profile.date, experiences: [
        { kind: 'Ally refused', topic: 'Collective defense', on: '2000-01-01', effect: -14 },
        { kind: 'Aid received', topic: 'Humanitarian assistance', on: profile.date, effect: 4 },
      ] }],
      guarantees: [{ sponsor: 'FRA', protected: 'CZE', against: 'DEU', from: '2000-01-01', until: '2005-01-01',
        credibility: .8, publicCredibility: .6 }],
    }
    await route.fulfill({ response, json: profile })
  })
  await open(page)
  await page.locator('.country-picker').selectOption('CZE')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const panel = page.locator('.foreign-office')
  await expect(panel.locator('.agreement')).toHaveCount(5)
  const filter = panel.getByLabel('Filter agreements')
  const search = panel.getByRole('searchbox', { name: 'Find a partner' })
  await filter.selectOption('theirs')
  await expect(panel.locator('.agreement')).toHaveCount(1)
  await expect(panel.locator('.agreement summary')).toContainText('Exports')
  await search.fill('fra')
  await expect(panel.getByRole('status')).toHaveText('No matching records.')
  await filter.selectOption('ours')
  await expect(panel.locator('.agreement summary')).toContainText('France')
  await expect(panel.locator('.agreement summary')).toContainText('Imports')
  await search.clear()
  await filter.selectOption('all')
  await panel.getByRole('button', { name: /Show all/ }).click()
  await expect(panel.locator('.agreement')).toHaveCount(6)
  await panel.locator('.guarantees summary').click()
  await expect(panel.locator('.guarantees')).toContainText('Public assessment 60%')
  const first = panel.locator('.agreement').first()
  await first.locator('summary').click()
  await expect(first.locator('.earlier')).toContainText('90 M USD')
  await expect(first.locator('meter')).toHaveAttribute('value', '55')
  await expect(first).toContainText('10 M USD')
  await page.setViewportSize({ width: 360, height: 760 })
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await panel.getByRole('button', { name: /Trust · 1/ }).click()
  await panel.locator('.contact summary').click()
  await expect(panel.locator('.experience .negative')).toHaveText('-14')
  await expect(panel.locator('.experience .positive')).toHaveText('+4')
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await panel.getByRole('button', { name: /Ongoing/ }).click()
  await first.locator('summary').click()
  await first.getByRole('button', { name: /View partner/ }).click()
  await expect(page.locator('.briefing .subject')).toHaveValue('FRA')
})
