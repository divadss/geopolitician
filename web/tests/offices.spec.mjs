import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { DatabaseSync } from 'node:sqlite'
import { fixtureSignIn } from './identity-fixture.mjs'
import startServer from './start-server.mjs'

const world = '/api/v1/worlds/world-2000'
const states = world + '/states'
const use = { baseURL: 'http://127.0.0.1:5189', storageState: join(tmpdir(), 'offices-' + randomUUID() + '.json') }
let stop, database
test.use(use)
test.beforeAll(async () => {
  test.setTimeout(120_000)
  stop = await startServer({ projects: [{ use }] }, (_, file) => { database = file })
})
test.afterAll(async () => { await stop?.() })

async function credentials(api) {
  const { csrfToken } = await (await api.get('/api/v1/session')).json()
  return { 'X-WorldSim-CSRF': csrfToken }
}

test('two players in the same government share the agenda and retain separate powers', async ({ browser, page }) => {
  test.setTimeout(180_000)
  const guest = await browser.newContext({ baseURL: use.baseURL, storageState: { cookies: [], origins: [] } })
  const errors = []
  page.on('pageerror', e => errors.push(e.message))
  try {
    const other = guest.request
    expect((await other.get(states + '/offices')).status()).toBe(401)
    await fixtureSignIn(other, 'reader')
    const db = new DatabaseSync(database)
    try { db.exec('INSERT INTO credit_daily_grants SELECT id, 100000, 10000 FROM account_users') }
    finally { db.close() }
    const headers = await credentials(page.request)
    const command = async kind => {
      const result = await page.request.post(world + '/commands', { data: { id: randomUUID(), kind }, headers, timeout: 60_000 })
      expect(result.ok()).toBe(true)
    }
    await command('month')
    await command('play')
    const market = await (await other.get(states + '/offices')).json()
    const c = market.countries.find(x => x.country === 'CZE')
    expect(c.offices.length).toBe(12)
    expect(new Set(c.offices.map(o => o.credits)).size).toBe(c.offices.length)
    const pm = c.offices.find(o => o.role === 'executive')
    const data = { id: randomUUID(), branch: market.branchId, version: market.version,
      country: c.country, term: c.term, form: c.form, party: pm.party, role: pm.role, credits: pm.credits }
    const taken = await other.post(states + '/appoint', { data, headers: await credentials(other) })
    expect(taken.ok()).toBe(true)
    const seat = (await taken.json()).seat
    const updated = await (await other.get(states + '/offices')).json()
    const finance = updated.countries.find(x => x.country === 'CZE').offices.find(o => o.role === 'Finance')
    await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({
      language: 'cs', tourDone: true, reduced: true, saver: true,
    })))
    await page.goto('/')
    await page.locator('.account-trigger').click()
    await page.locator('.account-dialog').getByRole('button', { name: 'Můj stát', exact: true }).click()
    const panel = page.locator('dialog.state-panel')
    await panel.getByRole('button', { name: 'Převzít vládu nebo funkci' }).click()
    await panel.getByTestId('office-country').selectOption('CZE')
    await panel.getByTestId('office-next').click()
    await expect(panel.locator('[data-office="executive"]')).toBeDisabled()
    await panel.locator('[data-office="Finance"]').click()
    await panel.getByTestId('office-next').click()
    await expect(panel.getByTestId('change-regime')).toHaveCount(0)
    const buy = panel.getByTestId('office-purchase')
    await expect(buy).toBeEnabled()
    await page.setViewportSize({ width: 390, height: 844 })
    await expect(buy).toBeInViewport()
    await buy.click()
    await expect(panel.locator('.office-desk h3').first()).toContainText('Ministr financí')
    await command('pause')
    const mine = await (await page.request.get(states + '/mine')).json()
    expect(mine.credits).toBe(10100 - finance.credits)
    expect(mine.appointment.powers.map(p => p.id).sort()).toEqual(['budget', 'levy', 'tax'])
    const profile = await (await page.request.get(world + '/security?territory=CZE&view=diplomacy')).json()
    expect(profile.directOrders).toEqual({ army: false, peace: false, trade: false })
    const trade = { countryId: 'CZE', caseId: 'case', expectedRevision: profile.revision }
    expect((await page.request.post(world + '/commands', {
      headers, data: { id: randomUUID(), kind: 'trade-request', trade },
    })).status()).toBe(403)
    const forged = { id: randomUUID(), branch: market.branchId, mandate: mine.appointment.mandate,
      seat, stateId: c.country, action: 'audit' }
    expect((await page.request.post(states + '/orders', { data: forged, headers })).status()).toBe(409)
    await panel.getByTestId('office-action').selectOption('tax')
    await panel.locator('.office-order input[type=number]').fill('22')
    await panel.getByTestId('office-submit').click()
    await expect(panel.locator('.office-order [role=status]')).toBeVisible()
    const cabinet = (await (await other.get(states + '/mine')).json()).appointment
    const bill = cabinet.agenda.find(m => m.action === 'tax' && m.value === 22)
    expect(bill.stage).toBe('clearance')
    const response = await other.post(states + '/orders', {
      headers: await credentials(other), data: { ...forged, action: 'clearance', target: bill.id, option: 'reject', confirm: true },
    })
    expect((await response.json()).result).toBe('rejected')
    await panel.getByRole('button', { name: 'Ukončit kariéru' }).click()
    await panel.getByRole('button', { name: 'Potvrdit odchod' }).click()
    await expect(panel).toContainText('Vaše kariéra skončila')
    await panel.getByTestId('office-country').selectOption('CZE')
    await panel.getByTestId('office-next').click()
    await panel.locator('[data-office="Defence"]').click()
    await expect(panel.locator('[data-office]')).toHaveCount(12)
    await panel.getByTestId('office-next').click()
    await expect(panel.getByTestId('office-purchase')).toHaveCount(0)
    const former = await (await page.request.get(states + '/mine')).json()
    expect(former.career.availableOn).toBe('2026-12-27')
    expect(former.career.ready).toBe(false)
    expect(former.appointment).toBeNull()
    expect((await (await other.get(states + '/mine')).json()).appointment.role).toBe('executive')
    expect(errors).toEqual([])
  } finally { await guest.close() }
})
