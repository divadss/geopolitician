import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { currencyUnits, formatMoney, shortMoney } from '../src/money.ts'
import { capitalPlaces } from '../src/capital-places.ts'
import { budgetTotals } from '../src/budget.ts'
import { mainTab, adjacentTab, groups, primary, territoryTabLabels } from '../src/territory-tabs.ts'
import { useBasemapOnly } from './map-fixture.mjs'
import { worldFrame } from '../src/map-scale.ts'

test('budget totals reconcile grants, contributions, investment and interest', () => {
  const base = { revenue: 80, publicConsumption: 40, publicInvestment: 8, transfers: 25, interest: 3 }
  for (const [europeanGrants, europeanContribution] of [[undefined, undefined], [7, 0], [4, 8]]) {
    const income = 80 + (europeanGrants ?? 0)
    const spending = 76 + (europeanContribution ?? 0)
    expect(budgetTotals({ ...base, europeanGrants, europeanContribution,
      primaryBalance: income - spending + base.interest })).toEqual({ income, spending, balance: income - spending })
  }
})

test('touch navigation follows visible sections and the source of a detail', () => {
  const sections = [...primary, ...groups.flatMap(group => group.tabs)]
  expect([...sections].sort()).toEqual(Object.keys(territoryTabLabels).filter(key => key !== 'battle').sort())
  const items = ['overview', 'energy', 'tax', 'economy', 'politics', 'military', 'food']
  expect(adjacentTab('economy', items, 1)).toBe('politics')
  expect(adjacentTab('tax', items, -1)).toBe('military')
  expect(adjacentTab('politics', items, 1)).toBe('military')
  expect(adjacentTab('military', items, 1)).toBe('tax')
  expect(adjacentTab('food', items, 1)).toBeUndefined()
  expect(adjacentTab('energy', items, 1)).toBe('food')
  expect(mainTab('battle', 'military')).toBe('military')
})

test('mobile Czech map, search and light territory inspector retain the active selection', async ({ page }, testInfo) => {
  test.setTimeout(240000)
  const errors = []
  page.on('pageerror', error => errors.push(error.message))
  await page.setViewportSize({ width: 390, height: 844 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs', theme: 'light', scale: 125 })))
  await page.goto('/')
  const layers = page.locator('.map-layers')
  const country = page.locator('.country-picker')
  await expect(country.locator('option[value="CZE"]')).toBeAttached({ timeout: 60000 })
  await layers.locator('summary').click()
  const civic = layers.getByRole('checkbox', { name: 'Aktivní občanské události' })
  await civic.check()
  await expect(layers.getByRole('status')).toContainText(/neprobíhají|Zasažené|Dotčené/)
  await layers.getByRole('button', { name: 'Skrýt vrstvy' }).click()
  await expect(civic).not.toBeChecked()
  await layers.locator('summary').click()
  await page.keyboard.press('Control+k')
  const search = page.locator('dialog.desk[open]')
  for (const name of ['Prague', 'Praha']) {
    await search.getByRole('searchbox').fill(name)
    await expect(search.getByText('Praha', { exact: true })).toHaveCount(2)
    await expect(search.getByText('Praha hlavní nádraží')).toBeVisible()
    await expect(search.getByText('Letiště Praha-Ruzyně')).toBeVisible()
  }
  await search.getByText('Region · Česko').click()
  await expect(page.locator('.territory-title h2')).toContainText('Praha')
  const navigation = page.locator('.territory-navigation')
  await expect(navigation.locator('.territory-tab')).toHaveCount(6)
  await expect(page.locator('.overview-indicators > div')).toHaveCount(4)
  const sheet = page.locator('.inspector[data-sheet]')
  await expect(sheet).toHaveAttribute('data-sheet', '1')
  expect((await sheet.boundingBox()).y).toBeGreaterThan(170)
  await page.getByRole('button', { name: 'Změnit výšku panelu' }).click()
  await expect(sheet).toHaveAttribute('data-sheet', '2')
  await navigation.getByRole('button', { name: 'Ekonomika' }).click()
  await navigation.getByLabel('Další sekce').click()
  for (const name of ['Území a obyvatelstvo', 'Veřejné finance a daně', 'Terminály']) {
    await expect(navigation.getByRole('button', { name }).locator('svg')).toBeVisible()
  }
  await navigation.getByLabel('Další sekce').press('Escape')
  const header = page.locator('.territory-header')
  await expect(page.locator('.territory-body')).toBeVisible()
  await expect.poll(() => page.locator('.territory-body').evaluate(el => el.clientHeight)).toBeGreaterThan(500)
  await expect.poll(() => header.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await expect(header).toHaveCSS('color', 'rgb(28, 48, 56)')
  await page.screenshot({ path: testInfo.outputPath('mobile-light.png') })
  await header.evaluate(el => {
    for (const [name, x] of [['touchstart', 300], ['touchend', 90]]) {
      const touch = new Touch({ identifier: 1, target: el, clientX: x, clientY: 40 })
      el.dispatchEvent(new TouchEvent(name, { touches: [touch], changedTouches: [touch] }))
    }
  })
  const politics = navigation.getByRole('button', { name: 'Politika' })
  await expect(politics).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: 'Ukázat na mapě', exact: true }).click()
  await expect(country).toHaveValue('CZE')
  await page.locator('.sheet-summon').click()
  await expect(politics).toHaveAttribute('aria-pressed', 'true')
  await expect(page.locator('.territory-title h2')).toContainText('Praha')
  expect(errors).toEqual([])
})

test('a settled month links the national overview, budget and tax accounts', async ({ page, request }, testInfo) => {
  test.setTimeout(360000)
  const path = '/api/v1/worlds/world-2000'
  const { date } = await (await request.get(path)).json()
  if (date < '2000-02-01') {
    const session = await (await request.get('/api/v1/session')).json()
    const response = await request.post(path + '/commands', { data: { id: randomUUID(), kind: 'month' },
      headers: { 'X-WorldSim-CSRF': session.csrfToken }, timeout: 240000 })
    expect(response.ok()).toBe(true)
  }
  const world = await (await request.get(path + '?territory=CZE')).json()
  const country = world.countries.find(c => c.id === 'CZE')
  const { rows } = await (await request.get(path + '/rankings')).json()
  const ranked = rows.find(row => row.id === 'CZE')
  const totals = budgetTotals(country.budget)
  expect(totals.income - totals.spending).toBeCloseTo(totals.balance, 5)
  const amount = value => formatMoney(value, country.currency, country.unitsPerDollar)
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 1280, height: 720 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'en', theme: 'light' })))
  await page.goto('/')
  await page.locator('.country-picker').selectOption('CZE', { timeout: 60000 })
  const panel = page.locator('.territory-body')
  await expect(panel.getByText('Nominal GDP per capita', { exact: true }).first()).toBeVisible()
  const gdp = panel.locator('.overview-indicators > div').filter({ hasText: 'Nominal GDP per capita' })
  await expect(gdp.locator('dd')).toContainText('$' + new Intl.NumberFormat('en', { maximumFractionDigits: 1 }).format(ranked.perCapita))
  await panel.getByText('Budget, sectors and suppliers', { exact: true }).click()
  const compact = value => new Intl.NumberFormat('en', { notation: 'compact', maximumFractionDigits: 2 }).format(value * 1e6 / country.unitsPerDollar)
  await expect(panel.locator('.pulse .flow').first()).toContainText(compact(totals.income))
  await expect(panel.locator('.pulse .flow').nth(1)).toContainText(compact(totals.spending))
  await panel.getByText('Open public finances →').click()
  const budget = panel.locator('.budget-accounts')
  await expect(budget).toBeInViewport()
  await expect.poll(() => budget.evaluate(section => {
    const bar = section.closest('.territory-body').querySelector('.folio-nav')
    return section.getBoundingClientRect().top >= bar.getBoundingClientRect().bottom
  })).toBe(true)
  for (const [label, value] of [['Total revenue', totals.income], ['Total spending', totals.spending], ['Budget balance', totals.balance]]) {
    await expect(budget.getByText(label, { exact: true }).locator('..').locator('dd')).toHaveText(amount(value))
  }
  await page.screenshot({ path: testInfo.outputPath('budget-light.png') })
  const navigation = page.locator('.territory-navigation')
  await navigation.getByLabel('More sections').click()
  await navigation.getByRole('button', { name: 'Public finances and taxes' }).click()
  await expect(panel.getByLabel('Current taxes')).toBeVisible()
  await expect(panel.getByLabel('Current taxes')).toContainText(amount(totals.balance))
  await page.locator('.country-picker').selectOption('DEU')
  await expect(panel.getByLabel('Current taxes')).toBeVisible()
  await expect(page.locator('.territory-title h2')).toContainText('Germany')
})

test('a civic marker opens its regional timeline and the layer survives reload', async ({ page }) => {
  test.setTimeout(180000)
  await useBasemapOnly(page)
  const territory = { id:'CZ-10', name:'Prague', longitude:14.42, latitude:50.08 }
  const id = 'test-petition'
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?.*)?$/, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('since')
    url.searchParams.delete('fromView')
    const response = await route.fetch({ url:url.href })
    const world = await response.json()
    world.civicMarkers = [{ id, territory, kind:'Petition', status:'Opened' }]
    const country = world.countries.find(item => item.id === 'CZE')
    if (country.safety) {
      country.safety.issues = [{ id, regionId:territory.id, request:'Test request', authority:'Test council',
        status:'Opened', reviewOn:'9999-12-31', committedFunding:0, fulfilledFunding:0,
        timeline:[{ date:world.date, kind:'Petition', detail:'Test hearing', lowAttendance:null, highAttendance:null }] }]
    }
    await route.fulfill({ response, json:world })
  })
  await page.goto('/')
  const layers = page.locator('.map-layers')
  const checkbox = layers.getByRole('checkbox', { name:'Active civic events' })
  await layers.locator('summary').click()
  await checkbox.check()
  await expect(layers.getByRole('status')).toContainText(/Affected regions\s*·\s*1/)
  await expect(page.locator('.civic-marker')).toHaveCount(1, { timeout:60000 })
  await expect(page.locator('.civic-marker img')).toHaveJSProperty('naturalWidth', 72)
  await page.reload()
  await layers.locator('summary').click()
  await expect(checkbox).toBeChecked()
  await layers.locator('summary').click()
  await page.locator('.civic-marker').click({ timeout:60000 })
  const issue = page.locator('#active-civic-case')
  await expect(issue).toHaveJSProperty('open', true)
  await expect(issue.getByText('Test hearing')).toBeInViewport()
  await page.unrouteAll({ behavior:'wait' })
})

test('dense civic events use map symbols and remain accessible by keyboard', async ({ page }) => {
  test.setTimeout(150000)
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('worldsim.showCivic', 'true'))
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?.*)?$/, async route => {
    const url = new URL(route.request().url())
    url.searchParams.delete('since')
    url.searchParams.delete('fromView')
    const response = await route.fetch({ url:url.href })
    const world = await response.json()
    // Place one event at the Mercator midpoint of the initial world bounds.
    const y = degrees => Math.asinh(Math.tan(degrees * Math.PI / 180))
    const latitude = Math.atan(Math.sinh((y(worldFrame.south) + y(worldFrame.north)) / 2)) * 180 / Math.PI
    world.civicMarkers = Array.from({ length: 101 }, (_, i) => ({
      id:'event-' + i, status:'Opened', kind:'Petition',
      territory: i ? { id:'test-' + i, name:'Site ' + i, longitude:100 + i / 50, latitude:5 } :
        { id:'CZ-10', name:'Prague', longitude:0, latitude },
    }))
    await route.fulfill({ response, json:world })
  })
  await page.goto('/')
  const layers = page.locator('.map-layers')
  await layers.locator('summary').click()
  const picker = layers.getByRole('combobox', { name:'Find civic event' })
  await expect(picker.locator('option')).toHaveCount(102)
  await expect(layers.getByRole('status')).toContainText(/In view\s*101/, { timeout:60000 })
  await expect(page.locator('.civic-marker')).toHaveCount(0)
  await layers.locator('summary').click()
  const canvas = page.locator('.maplibregl-canvas')
  await expect.poll(async () => {
    await canvas.hover()
    return canvas.getAttribute('title')
  }, { timeout: 30000 }).toContain('Prague')
  await canvas.click()
  await expect(page.locator('.territory-title')).toContainText('Prague')
  await page.getByRole('button', { name:'Close details' }).click()
  await layers.locator('summary').click()
  await picker.selectOption('event-0')
  await expect(page.locator('.territory-title')).toContainText('Prague')
  await page.unrouteAll({ behavior:'wait' })
})

test('atlas edition keeps geographic options, snapshot navigation and financial precision', async ({ page }) => {
  test.setTimeout(90000)
  const errors = []
  page.on('pageerror', e => errors.push(e.message))
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1',
    JSON.stringify({ language: 'cs', theme: 'light', reduced: true, tourDone: true })))
  await page.goto('/')
  const layers = page.locator('.map-layers > summary')
  await layers.click()
  await page.getByLabel('Zeměpisná síť').check()
  await layers.click()
  await page.reload()
  await layers.click()
  await expect(page.getByLabel('Zeměpisná síť')).toBeChecked()
  await layers.click()
  const history = page.locator('.time-track')
  await history.focus()
  await history.press('Home')
  await expect(page.locator('.timeline select')).toHaveValue('2000-01-01')
  await page.locator('.country-picker').selectOption('CZE')
  const panel = page.locator('.territory-body')
  await panel.getByRole('button', { name: 'Stručný přehled' }).click()
  await expect(panel.locator('#territory-economy-summary')).toHaveCount(0)
  await expect(panel.locator('.overview-indicators')).toBeVisible()
  await panel.getByRole('button', { name: 'Podrobný přehled' }).click()
  await expect(panel.locator('#territory-economy-summary')).toBeVisible()
  await page.locator('.territory-navigation').getByRole('button', { name: 'Ekonomika' }).click()
  const output = page.locator('.economic-edition > dl').first().locator('dd').first()
  await expect(output).toContainText('mld. Kč')
  await expect(output).not.toContainText('USD')
  await page.getByLabel('Podrobné částky a přepočet na USD').check()
  await expect(output).toContainText('mil. Kč')
  await expect(output).toContainText('USD')
  await expect(panel.getByText('31. prosince 1999', { exact: true }).first()).toBeVisible()
  await page.locator('.panel-close').first().click()
  await page.getByRole('button', { name: 'Žebříčky', exact: true }).click()
  const table = page.locator('.ranking-table')
  await expect(table.locator('thead')).toContainText('mil. USD')
  await expect(table.locator('tbody tr[aria-rowindex="2"]')).not.toContainText('mil. USD')
  await expect(page.locator('.ranking .topline')).toContainText('1. ledna 2000')
  await expect(page.locator('.ranking .topline')).not.toContainText('monthly rate')
  expect(errors).toEqual([])
})

test('political atlas keeps cities clear and dispatches beside the inspector', async ({ page }) => {
  await page.setViewportSize({ width: 1280, height: 720 })
  await page.goto('/')
  const layers = page.locator('.map-layers > summary')
  await layers.click()
  await page.locator('.layer-preset select').selectOption('atlas')
  await expect(page.getByLabel('Settlements', { exact: true })).toBeChecked()
  await expect(page.getByLabel('Latitude and longitude')).toBeChecked()
  await expect(page.getByLabel('Military', { exact: true })).not.toBeChecked()
  await layers.click()
  await page.locator('.country-picker').selectOption('CZE')
  const inspector = page.locator('.inspector')
  await expect(inspector.locator('.overview-indicators')).toBeVisible()
  await expect(page.locator('.military-marker')).toHaveCount(0)
  const before = await inspector.boundingBox()
  await page.locator('.timeline [aria-controls="world-dispatches"]').click()
  const events = page.locator('#world-dispatches')
  await expect(events).toBeVisible()
  const box = await events.boundingBox()
  expect(box.x + box.width).toBeLessThanOrEqual(before.x + 1)
  await expect.poll(() => inspector.boundingBox()).toEqual(before)
})

test('short amounts respect currency reforms before choosing the display scale', () => {
  const prior = currencyUnits.value
  try {
    currencyUnits.value = { TJR: { code: 'TJS', divisor: 1000 } }
    expect(shortMoney(2500, 'TJR')).toBe('2.5m TJS')
    expect(shortMoney(2_500_000, 'TJR')).toBe('2.5B TJS')
    expect(shortMoney(-2_500_000, 'USD')).toBe('-2.5T USD')
    expect(shortMoney(0.00005, 'USD')).toBe('50 USD')
  } finally {
    currencyUnits.value = prior
  }
})

test('opening capital symbols reference unique settlements in the atlas', async ({ request }) => {
  const { features } = await (await request.get('/maps/places.geojson')).json()
  const keys = features.map(({ properties }) => properties.id + '|' + properties.name)
  expect(new Set(capitalPlaces).size).toBe(capitalPlaces.length)
  expect(capitalPlaces).toContain('CZ-10|Prague')
  expect(capitalPlaces.filter(id => keys.indexOf(id) < 0 || keys.indexOf(id) !== keys.lastIndexOf(id))).toEqual([])
})
