import { expect, test } from '@playwright/test'
import { mercatorY, projectWorldPoint, useBasemapOnly } from './map-fixture.mjs'

test.use({ hasTouch: true })

test('country pins use the existing atlas, preserve the form and respect disabled countries', async ({ page }) => {
  const errors = []
  page.on('pageerror', error => errors.push(error.message))
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({
    language: 'en', tourDone: true, reduced: true, saver: true,
  })))
  await page.goto('/')
  const atlas = page.locator('.masthead select.country-picker')
  const map = page.locator('dialog.country-map')
  const canvas = page.locator('.maplibregl-canvas')
  const pin = field => field.locator('..').getByRole('button', { name: 'Select a country on the map' })
  const hit = async ([lng, lat], name) => {
    const { x, y } = projectWorldPoint([lng, lat], await map.locator('.map-canvas').boundingBox())
    if (name) {
      await expect.poll(async () => {
        await page.mouse.move(x, y)
        return map.locator('.country-hint b').allTextContents()
      }).toContain(name)
    }
    await page.mouse.click(x, y)
  }
  await expect(canvas).toBeVisible()
  const original = await atlas.inputValue()
  await page.getByRole('button', { name: 'Journal', exact: true }).click()
  const journal = page.locator('dialog.journal')
  const primary = journal.getByLabel('Main country')
  await primary.selectOption('CZE')
  await journal.getByRole('button', { name: 'Compare & trends' }).click()
  const partner = journal.getByLabel('Compare with')
  await journal.getByLabel('Chart metric').selectOption('births')
  await pin(primary).click()
  await expect(map).toBeVisible()
  await expect(map.locator('.maplibregl-canvas')).toHaveCount(1)
  await page.keyboard.press('Escape')
  await expect(map).toBeHidden()
  await expect(primary).toHaveValue('CZE')
  await expect(pin(primary)).toBeFocused()
  await pin(primary).click()
  await map.getByRole('button', { name: 'Show world' }).click()
  await hit([-64, -35], 'Argentina')
  await expect(map).toBeHidden()
  await expect(primary).toHaveValue('ARG')
  await pin(partner).click()
  await map.getByRole('button', { name: 'Show world' }).click()
  await hit([-29, 0])
  await expect(map.getByRole('status')).toContainText('borders')
  await hit([-64, -35], 'Argentina')
  await expect(map.getByRole('status')).toContainText('unavailable')
  await hit([-52, -10], 'Brazil')
  await expect(map).toBeHidden()
  await expect(partner).toHaveValue('BRA')
  await expect(primary).toHaveValue('ARG')
  await expect(journal.getByLabel('Chart metric')).toHaveValue('births')
  await expect(atlas).toHaveValue(original)
  await expect(canvas).toHaveCount(1)
  await expect(page.locator('.atlas .maplibregl-canvas')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(journal).toBeHidden()
  await page.setViewportSize({ width: 390, height: 844 })
  await pin(atlas).tap()
  await map.getByRole('button', { name: 'Show world' }).tap()
  // On a portrait screen MapLibre clamps the minimum world size to the viewport height.
  const bounds = await map.locator('.map-canvas').boundingBox()
  await page.touchscreen.tap(bounds.x + bounds.width / 2 - 52 / 360 * bounds.height,
    bounds.y + (.5 + mercatorY(-10)) * bounds.height)
  await expect(map).toBeHidden()
  await expect(atlas).toHaveValue('BRA')
  expect(errors).toEqual([])
})
