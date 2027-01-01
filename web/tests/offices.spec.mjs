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
    expect(c.offices.length).toBe(13)
    expect(c.offices.filter(o => o.role === 'presidency')).toHaveLength(1)
    expect(new Set(c.offices.map(o => o.credits)).size).toBe(c.offices.length)
    const pm = c.offices.find(o => o.role === 'executive')
    const data = { id: randomUUID(), branch: market.branchId, version: market.version,
      country: c.country, term: c.term, form: c.form, party: pm.party, role: pm.role, credits: pm.credits }
    const taken = await other.post(states + '/appoint', { data, headers: await credentials(other) })
    expect(taken.ok()).toBe(true)
    const seat = (await taken.json()).seat
    const executive = (await (await other.get(states + '/mine')).json()).cabinet
    expect(executive.council.constitution).toMatchObject({
      commander: 'President', control: 'Cabinet',
      declaration: { actor: 'Parliament', vote: 'Both' },
      mobilization: { actor: 'President', vote: 'Cabinet' },
    })
    expect(executive.council.defensiveOnly).toBe(true)
    expect(executive.powers.find(a => a.id === 'mobilization').authority).toBe('cabinet')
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
    // The preview compares two drafts against the same law, including a change
    // of destination. Only the selected draft may reach the head of government.
    await panel.locator('details.ministry-settlement summary').click()
    await panel.getByTestId('ledger-link-company').click()
    await expect(panel.getByTestId('office-action')).toHaveValue('levy')
    await expect(panel.locator('[data-testid=national-option] :checked')).toHaveAttribute('data-option', 'company')
    await panel.getByTestId('office-action').selectOption('budget')
    const source = panel.getByTestId('transfer-source')
    const destination = panel.getByTestId('transfer-destination')
    const share = panel.getByTestId('transfer-share')
    await source.selectOption('Education')
    await destination.selectOption('Healthcare')
    await share.fill('6')
    await panel.getByTestId('compare-transfer').click()
    await expect(panel.locator('[data-draft="B"]')).toHaveAttribute('aria-pressed', 'true')
    await share.fill('13')
    await destination.selectOption('Defence')
    const comparison = panel.getByTestId('transfer-preview')
    await expect(comparison.locator('tbody tr')).toHaveCount(3)
    const from = comparison.locator('[data-line="Education"] td')
    const base = mine.appointment.chapters.find(x => x.id === 'Education').total
    for (const [i, percent] of [6, 13].entries()) {
      const expected = new Intl.NumberFormat('cs-CZ', { maximumFractionDigits: 2 }).format(base * (1 - percent / 100))
      await expect(from.nth(i + 1)).toContainText(expected)
    }
    await share.fill('21')
    await expect(panel.getByTestId('office-submit')).toBeDisabled()
    await share.fill('13')
    await panel.locator('[data-draft="A"]').click()
    await expect(share).toHaveValue('6')
    await expect(destination).toHaveValue('Healthcare')
    const transfer = await panel.locator('.transfer-total b').innerText()
    expect(await panel.locator('.office-page').evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    const proposals = async () => (await (await other.get(states + '/mine')).json()).cabinet.office.agenda
    expect((await proposals()).filter(m => m.action === 'budget')).toHaveLength(0)
    await panel.getByTestId('office-submit').click()
    await expect(panel.locator('.office-order [role=status]')).toBeVisible()
    const transfers = (await proposals()).filter(m => m.action === 'budget')
    expect(transfers).toHaveLength(1)
    expect(transfers[0]).toMatchObject({ stage: 'clearance', target: 'Healthcare', option: 'Education', value: 6 })
    const reader = await guest.newPage()
    reader.on('pageerror', e => errors.push(e.message))
    await reader.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({
      language: 'cs', tourDone: true, reduced: true, saver: true,
    })))
    await reader.goto('/')
    await reader.locator('.account-trigger').click()
    await reader.locator('.account-dialog').getByRole('button', { name: 'Můj stát', exact: true }).click()
    const cabinetDesk = reader.locator('dialog.government-window')
    const clearance = cabinetDesk.locator('[data-stage="clearance"]')
    await expect(clearance).toHaveCount(1)
    await expect(clearance.locator('.motion-comparison b')).toHaveText(transfer)
    await expect(cabinetDesk.getByText('Školství → Zdravotnictví · 6 %', { exact: true })).toHaveCount(1)
    await expect(cabinetDesk.locator('[data-section=desk] b')).toBeVisible()
    await clearance.getByRole('button', { name: 'Odmítnout' }).click()
    await expect(clearance).toHaveCount(0)
    await cabinetDesk.locator('[data-section=history]').click()
    const history = cabinetDesk.locator('.state-minutes')
    await expect(history.locator('.record-latest')).toHaveCount(1)
    await expect(history.locator('.record-steps')).toBeHidden()
    await history.locator('.record-toggle').click()
    await expect(history.locator('.record-steps')).toContainText('Čeká na souhlas')
    await history.locator('.record-toggle').click()
    await cabinetDesk.locator('input[type=search]').fill('ceka na souhlas')
    await expect(history.locator('.record-steps')).toBeVisible()
    await cabinetDesk.locator('[data-section=actions]').click()
    await cabinetDesk.locator('[data-action=reform]').click()
    const amendments = cabinetDesk.getByTestId('reform-procedure')
    await amendments.selectOption('proportional')
    await expect(cabinetDesk.locator('.state-detail')).toContainText('Sainte-Laguë')
    await expect(cabinetDesk.locator('.state-detail')).toContainText('2 % hlasů')
    await amendments.selectOption('planned')
    await expect(cabinetDesk.locator('.state-detail')).toContainText('Vlastnictví majetku')
    await cabinetDesk.locator('[data-section=council]').click()
    const council = cabinetDesk.getByTestId('war-council')
    await expect(council).toContainText('Parlament · Obě komory samostatně')
    await expect(council).toContainText('Prezident republiky · Vláda')
    await expect(council).toContainText('Ústava nepřipouští útočnou válku.')
    for (const width of [390, 1440]) {
      await reader.setViewportSize({ width, height: 900 })
      await expect.poll(() => council.evaluate(e => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(1)
    }
    await cabinetDesk.locator('[data-section=intelligence]').click()
    const bureau = cabinetDesk.getByTestId('secret-service')
    await bureau.locator('summary').first().click()
    await bureau.getByTestId('service-funding').selectOption('30')
    const submitPolicy = bureau.locator('button[type=submit]')
    await bureau.locator('input[type=number]').first().fill('49')
    await expect(submitPolicy).toBeDisabled()
    await bureau.locator('input[type=number]').first().fill('35')
    await bureau.locator('input[type=checkbox]').last().check()
    await expect(submitPolicy).toBeEnabled()
    for (const width of [390, 1440]) {
      await reader.setViewportSize({ width, height: 900 })
      await expect.poll(() => bureau.evaluate(e => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(1)
    }
    const filed = reader.waitForResponse(r => r.url().endsWith('/states/orders') && r.request().method() === 'POST')
    await submitPolicy.click()
    const receipt = await filed
    expect(receipt.request().postDataJSON().service.policy.foreign).toBe(35)
    expect(receipt.ok()).toBe(true)
    await reader.close()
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
    const career = panel.locator('.career-tools summary')
    await expect(career).toHaveAccessibleName('Správa kariéry')
    await career.click()
    const retire = panel.getByRole('button', { name: 'Ukončit kariéru' })
    await expect(retire).toBeInViewport({ratio:1})
    await page.keyboard.press('Escape')
    await expect(retire).toBeHidden()
    await expect(career).toBeFocused()
    await career.click()
    await retire.click()
    await panel.getByRole('button', { name: 'Potvrdit odchod' }).click()
    await expect(panel).toContainText('Vaše kariéra skončila')
    await panel.getByTestId('office-country').selectOption('CZE')
    await panel.getByTestId('office-next').click()
    await panel.locator('[data-office="Defence"]').click()
    await expect(panel.locator('[data-office]')).toHaveCount(13)
    await expect(panel.locator('[data-office="presidency"]')).toContainText('Prezident republiky')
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
