import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { useBasemapOnly } from './map-fixture.mjs'
import { fixtureSignIn } from './identity-fixture.mjs'

test('player spends credits with preview, private receipt and public history', async ({ browser, baseURL, request, page: adminPage }) => {
  test.setTimeout(120000)
  const base = '/api/v1/worlds/world-2000'
  const api = base + '/interventions'
  const admin = await (await request.get('/api/v1/session')).json()
  const run = kind => request.post(base + '/commands', {
    headers: { 'X-WorldSim-CSRF': admin.csrfToken }, data: { id: randomUUID(), kind },
  })
  const visitor = await browser.newContext({ baseURL, storageState: { cookies: [], origins: [] } })
  try {
    expect((await visitor.request.get(api + '/mine')).status()).toBe(401)
    await fixtureSignIn(visitor.request, 'reader')
    const session = await (await visitor.request.get('/api/v1/session')).json()
    const headers = { 'X-WorldSim-CSRF': session.csrfToken }
    const policy = (await (await visitor.request.get(api + '?country=CZE')).json()).policy
    expect((await visitor.request.post(api + '/policy', { headers, data: policy })).status()).toBe(403)
    const page = await visitor.newPage()
    await useBasemapOnly(page)
    await page.goto('/')
    await expect(page.getByRole('button', { name: 'Preferences' })).toBeVisible()
    await page.keyboard.press('Control+k')
    const search = page.locator('dialog.desk[open]')
    await search.getByRole('searchbox').fill('Cesko')
    await search.getByText('Czechia', { exact: true }).click()
    expect((await run('play')).ok()).toBeTruthy()
    await page.getByRole('button', { name: 'Změnit za kredity · GDP per capita' }).click()
    const panel = page.locator('dialog.influence[open]')
    await expect(panel.getByText('Okamžitý dopad')).toBeVisible({ timeout: 20000 })
    await expect(panel.locator('.change').filter({ hasText: 'Počet obyvatel' })).toBeVisible()
    await page.setViewportSize({ width: 390, height: 844 })
    await expect.poll(() => panel.evaluate(node => node.scrollWidth <= node.clientWidth)).toBe(true)
    await panel.getByLabel('Ukazatel').selectOption('opinion')
    await panel.getByRole('combobox').last().selectOption('FJI')
    // The transaction commits but the tab never receives its HTTP response.
    let payments = 0
    await page.route('**/world-2000/interventions', async route => {
      if (route.request().method() !== 'POST') return route.continue()
      payments++
      const result = await route.fetch()
      expect(result.ok()).toBe(true)
      await route.abort()
    })
    await panel.getByRole('button', { name: 'Potvrdit za 100 kr.' }).click()
    await expect(panel.getByRole('button', { name: 'Ověřit účtenku' })).toBeVisible({ timeout: 20000 })
    await page.setViewportSize({ width: 1280, height: 900 })
    await page.reload()
    await expect(page.getByRole('button', { name: 'Account and credits' })).toHaveText('0 credits')
    await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
    await page.getByRole('button', { name: 'Změnit za kredity · GDP per capita' }).click()
    await expect(panel.getByText(/Provedeno/)).toBeVisible({ timeout: 20000 })
    await expect(panel.getByText(/Předchozí platba už proběhla/)).toBeVisible()
    expect(payments).toBe(1)
    await expect(panel.locator('strong')).toHaveText('0 kr.')
    await panel.getByRole('button', { name: 'Moje útraty' }).click()
    await expect(panel.locator('article')).toContainText('CZE FJI')
    const [receipt] = await (await visitor.request.get(api + '/mine')).json()
    expect((await (await request.get(api + '/receipt/' + receipt.order.id)).json()).receipt).toBeFalsy()
    expect((await (await visitor.request.get(api + '/mine')).json())).toHaveLength(1)
    expect(receipt.changes[0].after - receipt.changes[0].before).toBeCloseTo(1)
    expect((await visitor.request.post(api, { data: receipt.order })).status()).toBe(400)
    expect((await (await visitor.request.post(api, { data: receipt.order, headers })).json()).eventId).toBe(receipt.eventId)
    await panel.getByRole('button', { name: 'Historie země' }).click()
    await expect(panel.locator('article').first()).toContainText('FJI')
    const [news] = await (await request.get(api + '/history?country=CZE')).json()
    expect(news.id).toBe(receipt.eventId)
    expect(JSON.stringify(news)).not.toContain(session.account.id)
    expect(news).not.toHaveProperty('order')

    const history = await (await request.get('/api/v1/admin/accounts/' + session.account.id + '/spending')).json()
    expect(history.account).toMatchObject({ credits: 0, totalGranted: 100, totalSpent: 100, purchaseCount: 1 })
    expect(history.payments).toHaveLength(1)
    expect(history.payments[0]).toMatchObject({
      cost: 100, world: 'world-2000', date: receipt.date, eventId: news.id, country: 'CZE', partner: 'FJI',
      label: 'Mínění o jiné zemi', metric: 'opinion', direction: 1,
    })
    expect(history.payments[0].changes[0].after).toBe(receipt.changes[0].after)
    expect(JSON.stringify(history)).not.toContain(receipt.order.id)
  } finally {
    await run('pause')
    await visitor.close()
  }

  // Load the mobile directory at its target size. Resizing the live map beneath
  // an already open dialog can stall the first layout read on software WebGL.
  await adminPage.setViewportSize({ width: 390, height: 844 })
  await useBasemapOnly(adminPage)
  await adminPage.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await adminPage.goto('/')
  await adminPage.getByRole('button', { name: 'Účet a kredity' }).click()
  await adminPage.getByRole('button', { name: 'Správa účtů' }).click()
  const modal = adminPage.getByRole('dialog', { name: 'Správa účtů' })
  const player = modal.getByRole('row', { name: /Test Player/ })
  await expect(player.getByRole('cell').nth(1)).toHaveText(/100/)
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await modal.getByRole('row', { name: /Test Player/ }).getByRole('button', { name: 'Historie útrat' }).click()
  const payment = modal.locator('summary')
  await expect(payment).toContainText('−100 kreditů')
  await expect(modal.locator('dd')).toHaveText(['0', '100', '100', '1'])
  expect(await modal.locator('dd').evaluateAll(nodes => nodes.every(node => {
    const range = document.createRange()
    range.selectNodeContents(node)
    return range.getClientRects().length === 1
  }))).toBe(true)
  await expect(payment).toContainText('Mínění o jiné zemi')
  await expect(payment).toContainText('Česko (CZE) → Fidži (FJI)')
  await payment.click()
  await expect(modal.getByText(/Datum simulace/)).toContainText('world-2000')
  await expect(modal.locator('.change').first()).toContainText('→')
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
})
