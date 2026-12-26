import { expect, test } from '@playwright/test'
import { useBasemapOnly } from './map-fixture.mjs'

test.beforeEach(async ({ page }) => {
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1',
    JSON.stringify({ language: 'cs', theme: 'light', reduced: true, tourDone: true })))
})

test('atlas headlines clear the legend and scrubbing previews a date before committing', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 })
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?.*)?$/, async route => {
    const response = await route.fetch()
    const state = await response.json()
    state.events = [{
      id: 'dispatch', type: 'opinion_crisis', title: 'Test report', explanation: 'Fixture',
      countryId: 'CZE', regionId: null, causeId: null, date: state.date,
    }]
    await route.fulfill({ json: state })
  })
  await page.goto('/')
  await page.locator('.masthead .rail-search').click()
  await expect(page.getByRole('searchbox')).toBeVisible()
  await page.keyboard.press('Escape')
  await page.getByLabel('Ukazatel na mapě', { exact: true }).selectOption('gdp')
  const ticker = page.locator('.timeline .ticker')
  await expect(ticker).toContainText('Česko')
  const legend = page.locator('.legend').filter({ has: page.locator('.scope-label') })
  await expect(legend).toBeVisible()
  const key = await legend.boundingBox()
  expect(key.y + key.height).toBeLessThanOrEqual((await ticker.boundingBox()).y)
  const events = page.locator('.timeline [aria-controls="world-dispatches"]')
  await events.click()
  await page.locator('.map-layers summary').click()
  await expect(events).toHaveAttribute('aria-expanded', 'false')
  await page.locator('.layer-footer button').click({ trial: true })
  await events.click()
  await expect(page.locator('.map-layer-options')).toBeHidden()
  await events.click()

  const range = page.locator('.time-track')
  await expect(range).toBeVisible()
  const box = await range.boundingBox()
  await page.mouse.move(box.x + box.width - 6, box.y + box.height / 2)
  await page.mouse.down()
  await page.mouse.move(box.x + 5, box.y + box.height / 2, { steps: 4 })
  await expect(page.locator('.archive-preview')).toHaveText('1. ledna 2000')
  await expect(page.locator('.timeline select')).toHaveValue('')
  await page.mouse.up()
  await expect(page.locator('.timeline select')).toHaveValue('2000-01-01')
  await expect(ticker).toBeHidden()
  await range.press('End')
  await expect(page.locator('.timeline select')).toHaveValue('')
  await page.unrouteAll({ behavior: 'wait' })
})

test('resizing keeps the map tools, country measures and mobile rankings in reach', async ({ page }) => {
  await page.setViewportSize({ width: 1366, height: 768 })
  await page.goto('/')
  await page.getByLabel('Ukazatel na mapě', { exact: true }).selectOption('gdp')
  await page.locator('.country-picker').selectOption('CZE')
  await page.setViewportSize({ width: 809, height: 768 })
  await expect(page.locator('.rail-trigger')).toHaveAttribute('aria-expanded', 'false')
  await expect(page.locator('.rail .rail-search')).toBeVisible()
  await page.locator('.rail-trigger').click()
  await page.locator('.rail .rail-search').press('Escape')
  await expect(page.locator('.rail-trigger')).toBeFocused()
  await expect(page.locator('.inspector')).toBeVisible()
  const track = page.locator('.time-track')
  await expect(track).toBeVisible()
  const range = await track.boundingBox()
  await page.mouse.move(range.x + range.width - 6, range.y + range.height / 2)
  // Hit-test the normally transparent tooltip where it overlaps the inspector.
  await expect.poll(() => page.locator('.archive-preview').evaluate(el => {
    const box = el.getBoundingClientRect()
    el.style.pointerEvents = 'auto'
    const hit = document.elementFromPoint(box.x + box.width / 2, box.y + box.height / 2)
    el.style.removeProperty('pointer-events')
    return hit === el
  })).toBe(true)
  const footer = page.locator('.map-footer')
  await expect(footer.locator('.legend-indicator')).toContainText('Reálné HDP na obyvatele')
  await expect(footer.locator('.scope-label')).toBeVisible()
  const zoom = page.locator('.maplibregl-ctrl-zoom-in')
  await expect(zoom).toBeVisible()
  await expect.poll(async () => {
    const bounds = await footer.boundingBox()
    return bounds.x + bounds.width <= (await zoom.boundingBox()).x
  }).toBe(true)
  const menu = page.locator('.map-options')
  await menu.click()
  await expect(page.getByLabel('Ukazatel na mapě', { exact: true })).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(menu).toBeFocused()
  await expect(page.locator('.inspector')).toBeVisible()
  await page.getByRole('button', { name: 'Zavřít podrobnosti' }).click()

  await page.setViewportSize({ width: 320, height: 640 })
  await page.locator('.country-picker').selectOption('CZE')
  const measures = page.locator('.overview-indicators > div')
  await expect(measures).toHaveCount(4)
  await expect(measures.last()).toBeInViewport({ ratio: 0.99 })
  await page.getByRole('button', { name: 'Zavřít podrobnosti' }).click()
  await page.locator('.timeline select').selectOption('2000-01-01')
  await expect(page.locator('.back-live')).toBeVisible()
  expect((await page.locator('.timeline').boundingBox()).height).toBeLessThan(55)
  await page.getByRole('button', { name: 'Živě', exact: true }).click()
  await page.getByRole('button', { name: 'Žebříčky' }).click()
  await expect(page.locator('.ranking-table tbody tr').first()).toBeInViewport()
  await page.locator('.ranking-tools-toggle').click()
  await expect(page.locator('.ranking .topline button').first()).toBeVisible()
})
