import { expect, test } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { DatabaseSync } from 'node:sqlite'
import { fixtureSignIn } from './identity-fixture.mjs'
import startServer from './start-server.mjs'

const world = '/api/v1/worlds/world-2000'
const states = world + '/states'
const use = { baseURL: 'http://127.0.0.1:5187', storageState: join(tmpdir(), 'office-' + randomUUID() + '.json') }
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

test('founding, exclusive territory, office and public recognition share a single live world', async ({ browser, page }) => {
  test.setTimeout(200_000)
  const guest = await browser.newContext({ baseURL: use.baseURL, storageState: { cookies: [], origins: [] } })
  const error = []
  page.on('pageerror', e => error.push(e.message))
  try {
    const other = guest.request
    expect((await other.get(states + '/mine')).status()).toBe(401)
    await fixtureSignIn(other, 'reader')
    const db = new DatabaseSync(database)
    try {
      // Give both accounts the same history on this run's disposable database.
      db.exec('INSERT INTO credit_daily_grants SELECT id, 100000, 3000 FROM account_users')
    } finally { db.close() }
    const reader = await credentials(other)
    const headers = await credentials(page.request)
    const command = async kind => {
      const result = await page.request.post(world + '/commands', { data: { id: randomUUID(), kind }, headers, timeout: 60_000 })
      expect(result.ok()).toBe(true)
    }
    await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({
      language: 'cs', tourDone: true, reduced: true, saver: true,
    })))
    // Hold the first world frame until the account has opened the wizard.
    // Its arrival must not be mistaken for switching worlds.
    const first = Promise.withResolvers()
    await page.route(url => url.pathname === world, async route => {
      await first.promise
      await route.continue()
    }, { times: 1 })
    try {
      await page.goto('/')
      await page.locator('.account-trigger').click()
      await page.locator('.account-dialog').getByRole('button', { name: 'Můj stát', exact: true }).click()
    } finally { first.resolve() }
    const panel = page.locator('dialog.state-panel')
    const next = panel.getByTestId('state-advance')
    // Use the scenario's own ledger. Affected regions disclose the custody rule
    // before payment. Merely exploring an offer cannot dispatch anything.
    const options = await (await page.request.get(states + '/regions')).json()
    let affected
    for (const region of options.regions.filter(r => r.parent === 'FRA')) {
      const offer = await (await page.request.get(states + '/offer?region=' + encodeURIComponent(region.id))).json()
      if (offer.offer.nuclearWithdrawal) { affected = region; break }
    }
    expect(affected).toBeTruthy()
    await panel.locator('.region-filters select').selectOption(affected.parent)
    await panel.locator(`[data-region="${affected.id}"]`).click()
    await next.click()
    await panel.locator('[data-form=parliament]').click()
    await next.click()
    await expect(panel.getByTestId('withdrawal-rule')).toContainText('Jaderné zbraně zůstanou původnímu státu')
    await panel.locator('[data-route=convention]').click()
    await next.click()
    await panel.locator('[name=state-name]').fill('Země Blankytná')
    await next.click()
    await expect(panel.getByTestId('withdrawal-rule')).toContainText('přesměruje zásilky')
    await panel.locator('.state-steps button').first().click()
    // Fail closed on a malformed or obsolete offer without selectable events.
    await page.route(url => url.pathname === states + '/offer' && url.searchParams.get('region') === 'CZ-10', async route => {
      const response = await route.fetch()
      const json = await response.json()
      for (const path of json.offer.routes) path.obstacle = 'Chybí podpora 55 % hlasujících nebo účast 50 %.'
      await route.fulfill({ response, json })
    }, { times: 1 })
    await panel.locator('.region-filters select').selectOption('CZE')
    await panel.locator('[data-region="CZ-10"]').click()
    await expect(panel.locator('.state-cutout .local .chosen')).toBeVisible()
    await expect(panel.locator('.state-total b')).toHaveText('1 000 kreditů')
    await expect(panel.getByRole('status')).toContainText('Tento region zatím nesplňuje podmínky')
    await expect(panel.locator('.state-total')).not.toContainText('herních dnů')
    await expect(next).toHaveText('Zobrazit podmínky')
    await next.click()
    await expect(panel.locator('[data-form]:disabled')).toHaveCount(16)
    await expect(panel.locator('[data-route]')).toHaveCount(0)
    await expect(next).toBeDisabled()
    await panel.locator('.state-steps button').first().click()
    const filter = panel.locator('.region-filters input')
    await filter.fill('CZ-20')
    await expect(panel.locator('[data-region="CZ-10"]')).toHaveCount(0)
    await expect(next).toBeDisabled()
    await filter.fill('')
    await panel.locator('[data-region="CZ-10"]').click()
    await next.click()
    const steps = panel.locator('.state-steps button')
    await expect(steps.nth(1)).toHaveAttribute('aria-current', 'step')
    await expect(panel.locator('[data-form]')).toHaveCount(16)
    await expect(panel.locator('[data-route]')).toHaveCount(0)
    await panel.locator('[data-form=president]').click()
    await next.click()
    await expect(steps.nth(2)).toHaveAttribute('aria-current', 'step')
    await expect(next).toBeDisabled()
    await expect(panel.getByTestId('withdrawal-rule')).toHaveCount(0)
    await expect(panel.locator('[data-route=coup], [data-locked=coup]')).toHaveCount(0)
    await expect(panel.locator('[data-locked=decolonization], [data-locked=federation]')).toHaveCount(0)
    await expect(panel.locator('[data-route=convention]')).toBeEnabled()
    await expect(panel.locator('[data-route=civicStrike]')).toBeEnabled()
    await panel.locator('[data-route=vote]').click()
    await next.click()
    await panel.locator('[name=state-name]').fill('Vltavská země')
    await panel.locator('.state-identity details summary').first().click()
    const veto = panel.locator('select:has(option[value="qualified"])')
    await veto.selectOption('qualified')
    const change = panel.locator('.charter-changes')
    await expect(change).toContainText('dvě třetiny')
    await expect(change).toContainText('+50')
    const preview = await panel.locator('.state-total b').innerText()
    const amended = page.waitForResponse(r => r.url().endsWith(states + '/quote'))
    await next.click()
    const { quote } = await (await amended).json()
    expect(quote.articlePrice).toBe(50)
    expect(quote.credits).toBe(quote.basePrice + quote.charterPrice + quote.routePrice)
    await expect(panel.locator('.state-total b')).toHaveText(preview)
    await expect(panel.getByText('Volitelné články')).toBeVisible()
    const invalid = await page.request.post(states + '/quote', { data: { ...quote.draft, form: 'personal' }, headers })
    expect(invalid.status()).toBe(409)
    expect((await invalid.json()).detail).toContain('nevede')
    await steps.nth(1).click()
    await panel.locator('[data-form=personal]').click()
    await expect(steps.nth(3)).toBeDisabled()
    await expect(panel.locator('.state-total b')).toHaveText('1 450 kreditů')
    await next.click()
    await expect(panel.locator('[data-route=vote], [data-locked=vote]')).toHaveCount(0)
    await expect(next).toBeDisabled()
    await panel.locator('[data-route=coup]').click()
    await expect(panel.locator('.state-total b')).toHaveText('1 750 kreditů')
    await steps.nth(1).click()
    await panel.locator('[data-form=junta]').click()
    await next.click()
    await expect(next).toBeDisabled()
    await expect(panel.locator('[data-route=officers]')).toBeEnabled()
    await expect(panel.locator('[data-route=militaryMandate]')).toBeEnabled()
    await panel.locator('[data-route=militaryMandate]').click()
    await expect(panel.locator('.state-events .state-detail')).toContainText('vojenskou radu')
    await next.click()
    await expect(panel.locator('[name=state-name]')).toHaveValue('Vltavská země')
    await steps.nth(1).click()
    await panel.locator('[data-form=parliament]').click()
    await next.click()
    await panel.locator('[data-route=vote]').click()
    await next.click()
    await expect(panel.locator('[name=state-name]')).toHaveValue('Vltavská země')
    await panel.locator('.flag-schemes button').nth(2).click()
    const offer = page.waitForResponse(r => r.url().endsWith(states + '/quote'))
    await next.click()
    const terms = await (await offer).json()
    expect(terms.quote.credits).toBe(1000)
    await expect(next).toHaveText('Rezervovat 1 000 kreditů')
    await expect(next).toBeDisabled()
    // At the smallest layout the price and date must leave room for both
    // controls, even at the largest reading scale supported by the atlas.
    await page.setViewportSize({ width: 320, height: 640 })
    await panel.evaluate(el => el.style.setProperty('--reading-scale', '1.25'))
    const back = panel.getByRole('button', { name: 'Zpět', exact: true })
    await expect(back).toBeInViewport({ ratio: 1 })
    await expect(next).toBeInViewport({ ratio: 1 })
    expect(await back.evaluate(button => {
      const range = document.createRange()
      range.selectNodeContents(button)
      return range.getClientRects().length
    })).toBe(1)
    await panel.evaluate(el => el.style.removeProperty('--reading-scale'))
    await page.setViewportSize({ width: 1280, height: 720 })
    await page.route('**/states/reserve', route => route.fulfill({
      status: 409, json: { detail: 'Podmínky se změnily. Zkontrolujte nabídku znovu.' },
    }), { times: 1 })
    await command('play')
    await next.click()
    await expect(panel.locator('[name=state-name]')).toHaveValue('Vltavská země')
    await expect(panel.getByRole('alert')).toContainText('Podmínky se změnily')
    await next.click()
    await expect(panel.locator('.state-signature h3')).toHaveText('Vltavská země')
    const reservation = page.waitForResponse(r => r.url().endsWith(states + '/reserve'))
    await next.click()
    const receipt = await (await reservation).json()
    expect(receipt.status).toBe('Preparing')
    expect(receipt.order.flexibleDate).toBe(true)
    const days = (Date.parse(receipt.effective) - Date.parse(receipt.confirmed)) / 86400000
    expect(days).toBeGreaterThanOrEqual(8)
    expect(days).toBeLessThanOrEqual(40)
    const stolen = { ...receipt.order, id: randomUUID(), draft: { ...receipt.order.draft, name: 'Druhá republika' } }
    expect((await other.post(states + '/reserve', { data: stolen, headers: reader })).status()).toBe(409)
    await command('pause')
    const selectable = async () => (await (await other.get(states + '/regions')).json()).regions.some(r => r.id === 'CZ-10')
    expect(await selectable()).toBe(false)
    await command('month')
    await command('step')
    await panel.locator('.state-reload').click()
    await expect(panel.locator('.state-office-banner h3')).toHaveText('Vltavská země')
    const mine = await (await page.request.get(states + '/mine')).json()
    expect(mine.credits).toBe(2100)
    expect(mine.claim.status).toBe('Founded')
    const { story, partition } = mine.cabinet.state
    expect(story.local.on).toBe(receipt.confirmed)
    expect(story.garrison.on < story.trade.on).toBe(true)
    expect(story.trade.on).toBe(receipt.effective)
    expect(partition.pensions.recipients).toBe(partition.pensionRecipients)
    expect(partition.pensions.retainedMonthly + partition.pensions.monthly).toBeCloseTo(partition.pensions.previousMonthly, 6)
    const treaty = mine.cabinet.powers.find(a => a.id === 'treaty')
    expect(treaty.approval.body).toBe('chamber')
    expect(treaty.approval.members).toBe(mine.cabinet.people.seats)
    expect(mine.cabinet.powers.find(a => a.id === 'reform').enactmentDays).toBe(7)
    expect(await selectable()).toBe(false)
    const stranger = await (await other.get(states + '/mine')).json()
    expect(stranger.cabinet).toBeNull()
    expect(stranger.credits).toBe(3100)
    const order = { id: randomUUID(), stateId: receipt.stateId, branch: mine.branchId, mandate: mine.cabinet.office.leader.mandate,
      action: 'answer', target: 'supplies', option: 'accept' }
    expect((await other.post(states + '/orders', { headers: reader, data: order })).status()).toBe(409)
    await expect(panel.locator('.state-office-content')).toBeVisible()
    await panel.evaluate(el => el.style.setProperty('--reading-scale', '1.25'))
    for (const viewport of [{ width: 320, height: 640 }, { width: 740, height: 360 }]) {
      await page.setViewportSize(viewport)
      await expect(panel.locator('[data-section=history]')).toBeInViewport({ ratio: 1 })
      await expect(panel.getByRole('button', { name: 'Nové rozhodnutí', exact: true })).toBeInViewport({ ratio: 1 })
      expect(await panel.locator('.state-desk-tabs').evaluate(nav =>
        nav.scrollWidth <= nav.clientWidth && nav.scrollHeight <= nav.clientHeight)).toBe(true)
    }
    await panel.evaluate(el => el.style.removeProperty('--reading-scale'))
    await page.setViewportSize({ width: 390, height: 844 })
    expect(await panel.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    const reports = panel.locator('.office-reports')
    const visitSummary = reports.locator('.return > details').first()
    await expect(visitSummary).not.toHaveAttribute('open', '')
    await visitSummary.locator('summary').press('Enter')
    await expect(visitSummary).toHaveAttribute('open', '')
    await visitSummary.locator('summary').press('Space')
    await expect(visitSummary).not.toHaveAttribute('open', '')
    await panel.locator('.state-file button.primary:enabled').first().click()
    await expect(panel.locator('.state-note[role=status]')).toBeVisible()
    await panel.locator('[data-section=actions]').click()
    await panel.locator('[data-action=treaty]').click()
    const approval = panel.getByTestId('approval')
    if (treaty.approval.members) await expect(approval).toContainText(treaty.approval.required + ' / ' + treaty.approval.members)
    else await expect(approval).toHaveCount(0)
    await panel.locator('[data-action=prioritize]').click()
    await expect(approval).toHaveCount(0)
    await panel.locator('[data-section=diplomacy]').click()
    await expect(panel.getByRole('heading', { name: 'Vltavská země' })).toHaveCount(1)
    await expect(panel.locator('.state-relations')).not.toContainText('Nahlásit název nebo vlajku')
    await panel.getByRole('button', { name: 'Území', exact: true }).click()
    const border = panel.getByTestId('territory-map')
    const road = border.locator('.connections button')
    const links = mine.cabinet.frontier.crossings
    expect(links).toHaveLength(1)
    expect(links[0]).toMatchObject({ from: 'CZ-10', to: 'CZ-20', country: 'CZE' })
    await expect(border.getByTestId('open-crossings')).toContainText(links[0].obstacle ? '0 / 1' : '1 / 1')
    await expect(border.locator('svg .local')).toBeVisible()
    await expect(road).toHaveAttribute('aria-pressed', 'false')
    if (links[0].obstacle === 'war') await expect(road).toContainText('Uzavřeno kvůli válce')
    await road.click()
    await expect(border.locator('svg .selected')).toBeVisible()
    await expect(road).toHaveAttribute('aria-pressed', 'true')
    expect(await border.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    await expect(panel.locator('.state-relations table').first()).toContainText('Praha')
    await expect(panel.locator('.state-relations table').first()).toContainText('Vltavská země')
    await panel.getByRole('button', { name: 'Mapa uznání' }).click()
    const legend = page.locator('.recognition-legend')
    const verifyMap = async diplomatic => {
      const review = new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'long', timeZone: 'UTC' }).format(new Date(diplomatic.reviewed))
      const total = diplomatic.positions.filter(p => p.recognition).length
      await expect(legend).toContainText(review)
      await expect(legend).toContainText('Uznáno ' + total)
      await expect(legend).toContainText('Bez uznání ' + (diplomatic.positions.length - total))
      expect(await legend.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    }
    await expect(legend).toContainText('Vltavská země')
    await verifyMap(mine.cabinet.state.diplomacy)
    const changes = page.locator('.recognition-changes')
    await expect(changes).toHaveCount(0)
    // Keep the last confirmed figures during a network failure. Retrying
    // must pick up the new review without reopening the state panel.
    const profileUrl = states + '/public/' + receipt.stateId
    const interrupted = route => route.fulfill({ status: 503 })
    await page.route(profileUrl, interrupted)
    await command('month')
    await command('step')
    const updated = (await (await page.request.get(profileUrl)).json()).diplomacy
    expect(updated.reviewed > mine.cabinet.state.diplomacy.reviewed).toBe(true)
    const retry = legend.getByRole('button', { name: 'Zkusit znovu' })
    await expect(retry).toBeVisible()
    await verifyMap(mine.cabinet.state.diplomacy)
    await page.unroute(profileUrl, interrupted)
    await retry.click()
    await verifyMap(updated)
    await expect(retry).toHaveCount(0)
    const former = new Map(mine.cabinet.state.diplomacy.positions.map(p => [p.country, p.recognition]))
    const reversals = updated.positions.filter(p => former.has(p.country) && former.get(p.country) !== p.recognition)
    if (reversals.length) {
      await changes.locator('summary').click()
      await expect(changes.getByRole('button')).toHaveCount(reversals.length)
      await expect(changes.getByRole('button').first()).toContainText(reversals[0].recognition ? 'Uznáno' : 'Bez uznání')
      const partner = await changes.locator('button b').first().innerText()
      await changes.getByRole('button').first().click()
      await expect(changes).not.toHaveAttribute('open')
      await expect(changes.locator('summary')).toBeFocused()
      await expect(changes.locator('summary span')).toContainText(partner)
      await expect(changes.locator('button[aria-current=location] b')).toHaveText(partner)
    } else await expect(changes).toHaveCount(0)
    await page.locator('.recognition-locate').click()
    await expect(changes.locator('summary span')).toHaveCount(0)
    await expect(page.locator('.recognition-pin')).toBeInViewport({ ratio: 0.9 })
    await expect(page.locator('.recognition-pin svg use')).toHaveAttribute('href', /^#/)
    await page.locator('.recognition-pin').click()
    await page.locator('.recognition-tools').getByRole('button', { name: 'Profil státu' }).click()
    await expect(panel.locator('.state-signature h3')).toHaveText('Vltavská země')
    await expect(panel.locator('.state-office-banner')).toHaveCount(0)
    await panel.getByRole('button', { name: 'Ústava', exact: true }).click()
    await expect(panel.locator('.founding-history li')).toHaveCount(3)
    await expect(panel.locator('.founding-history')).toContainText(story.garrison.text)
    await expect(panel.getByTestId('charter-record')).toContainText('Parlamentní republika')
    await expect(panel.getByTestId('charter-record')).toContainText('Ponechat stávající pravidla')
    await panel.getByRole('button', { name: 'Protokol o předání', exact: true }).click()
    await expect(panel.getByTestId('resident-rights')).toContainText('Bez vzájemné dohody')
    await expect(panel.getByText('Odhad počtu příjemců důchodů')).toBeVisible()
    await expect(panel.getByTestId('pension-report')).toContainText('Důchodové nároky při rozdělení')
    await expect(panel.getByTestId('debt-handover')).toBeVisible()
    await expect(panel.getByTestId('debt-handover').getByText(/^Při rozdělení/).first()).toContainText('mil. CZK')
    expect(await panel.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    expect((await other.get(states + '/reports')).status()).toBe(403)
    await panel.getByRole('button', { name: 'Nahlásit název nebo vlajku' }).click()
    const review = panel.locator('.state-reports')
    await review.getByRole('button', { name: 'Odeslat k posouzení' }).click()
    await expect(review.getByRole('status')).toBeVisible()
    await review.locator('.state-close').click()
    await panel.locator('.state-heading .state-close').click()
    await page.locator('.recognition-legend button').click()
    await page.locator('.account-trigger').click()
    await page.locator('.account-dialog').getByRole('button', { name: 'Můj stát', exact: true }).click()
    await panel.locator('.state-queue').click()
    await review.getByRole('button', { name: 'Použít neutrální náhradu' }).click()
    await expect(review.getByText('Žádná nevyřízená hlášení.')).toBeVisible()
    await review.locator('.state-close').click()
    await expect(panel.locator('.state-office-banner h3')).toHaveText(receipt.stateId)
    await panel.getByRole('button', { name: 'Požádat o přezkum' }).click()
    await review.getByRole('button', { name: 'Odeslat k posouzení' }).click()
    await expect(review.getByRole('status')).toBeVisible()
    await review.locator('.state-close').click()
    await panel.locator('.state-queue').click()
    await review.getByRole('button', { name: 'Obnovit původní podobu' }).click()
    await expect(review.getByText('Žádná nevyřízená hlášení.')).toBeVisible()
    await review.locator('.state-close').click()
    await expect(panel.locator('.state-office-banner h3')).toHaveText('Vltavská země')
    await panel.locator('[data-section=history]').click()
    const term = panel.locator('.state-office-content .state-file').first()
    await expect(term).toContainText('Politická kariéra 1')
    await expect(term).toContainText('dosud')
    await page.setViewportSize({ width: 320, height: 640 })
    expect(await panel.locator('.state-office-content .state-scroll').evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    // A proposed treaty is distinct from a ratified agreement. Opening its
    // terms must leave room for both the vote and its optional political cost.
    const negotiation = structuredClone(mine)
    const power = negotiation.cabinet.powers.find(a => a.id === 'treaty')
    power.obstacle = null
    power.approval = { body: 'chamber', members: 106, required: 54, upperMembers: 30, upperRequired: 16 }
    negotiation.cabinet.proposals = [{
      id: randomUUID(), topic: 'treaty', clause: 'embassy', applicant: 'AUT', offered: mine.date,
      expires: new Date(Date.parse(mine.date) + 30 * 86400000).toISOString().slice(0, 10),
      round: 1, years: 3, share: 100, amountUsd: 0,
      sender: { country: 'AUT', authority: 'executive' }, recipient: { country: receipt.stateId, authority: power.authority },
    }]
    let officeView = negotiation
    await page.route('**/states/mine', route => route.fulfill({ json: officeView }))
    await panel.locator('.state-reload').click()
    await panel.locator('[data-section=desk]').click()
    const proposal = panel.getByTestId('joint-proposal')
    await expect(proposal).toContainText('Platnost smlouvy · 3 roky')
    await expect(proposal.getByTestId('approval')).toContainText('Dolní komora 54 / 106')
    await expect(proposal.getByTestId('approval')).toContainText('Horní komora 16 / 30')
    await proposal.getByRole('button', { name: 'Přijmout podmínky' }).click()
    await expect(proposal.getByRole('checkbox', { name: 'Jednat s nerozhodnutými členy · Politický kapitál −10' })).toBeVisible()
    await expect(proposal.getByRole('button', { name: 'Předložit ke schválení' })).toBeVisible()
    expect(await proposal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    await proposal.getByRole('button', { name: 'Zrušit' }).click()
    await expect(proposal.getByRole('button', { name: 'Protinávrh' })).toBeVisible()
    // Exercise a late save on a narrow screen without advancing the live world for decades.
    const retired = structuredClone(mine)
    retired.date = '2026-01-02'
    const { office, people } = retired.cabinet
    retired.cabinet.age = 64
    Object.assign(office.leader, { status: 'deceased', born: '1956-02-02', since: '2021-01-02', dead: '2021-01-02' })
    people.upper = 30
    people.seats = 106
    people.parties = [
      { id: 'a', name: 'Česká strana sociálně demokratická', support: 27.18, poll: 27.87, seats: 30, upper: 8 },
      { id: 'b', name: 'Green future · Vltavská země 2009', support: 72.82, poll: 72.13, seats: 76, upper: 22 },
    ]
    officeView = retired
    await panel.locator('.state-reload').click()
    await expect(panel.locator('.state-office-banner')).toContainText('Datum úmrtí')
    await expect(panel.locator('.state-office-banner')).not.toContainText('Politický kapitál')
    await panel.locator('[data-section=politics]').click()
    await expect(panel.locator('.state-meters span').filter({ hasText: 'Věk při úmrtí' }).locator('b')).toHaveText('64 let')
    const results = panel.locator('table.state-two-houses')
    await expect(results.locator('tbody tr')).toHaveCount(2)
    await expect(results).toContainText('Zelená budoucnost · Vltavská země 2009')
    await results.evaluate(el => el.scrollIntoView({ block: 'start' }))
    await expect(panel.locator('.state-heading .state-close')).toBeInViewport({ ratio: 1 })
    expect(await results.evaluate(table => {
      const row = table.querySelector('tbody tr')
      const tableRight = table.getBoundingClientRect().right
      return [...row.querySelectorAll('td')].every(cell => {
        const range = document.createRange()
        range.selectNodeContents(cell)
        return range.getClientRects().length === 1 && range.getBoundingClientRect().right <= tableRight + 1
      })
    })).toBe(true)
    // The title of the founding region may have changed while two other
    // districts of the same state remain occupied. Pick only from those.
    const exile = structuredClone(mine)
    const cabinet = exile.cabinet
    cabinet.state.status = 'In exile'
    Object.assign(cabinet.office.leader, { status: 'exile', cause: 'occupation' })
    const returnRegions = ['CZ-31', 'CZ-64']
    cabinet.powers = [{ id: 'restore', authority: 'diplomacy', power: 'Negotiate', sponsor: 'foreign', days: 8, returnRegions }]
    cabinet.sheets = { 'CZ-31': 'CZE', 'CZ-64': 'CZE' }
    cabinet.frontier.districts = returnRegions.map((region, i) => ({
      region, sovereign: receipt.stateId, occupier: i ? 'SVK' : 'DEU', administrator: receipt.stateId, treasury: receipt.stateId,
    }))
    officeView = exile
    await panel.locator('.state-reload').click()
    await expect(panel.locator('.state-office-banner')).toContainText('V exilu')
    await expect(panel.locator('.state-office-banner')).not.toContainText('Praha')
    await panel.locator('[data-section=diplomacy]').click()
    await panel.getByRole('button', { name: 'Území', exact: true }).click()
    const occupied = border.locator('svg path.occupied')
    await expect(occupied).toHaveCount(2)
    expect(await occupied.evaluateAll(paths => new Set(paths.map(p => getComputedStyle(p).fill)).size)).toBe(2)
    await panel.locator('[data-section=actions]').click()
    const request = panel.locator('form.state-detail')
    await expect(request.locator('select option')).toHaveCount(2)
    await expect(request).toContainText('Okupace · Německo')
    await request.locator('select').selectOption('CZ-64')
    await expect(request).toContainText('Okupace · Slovensko')
    await expect(request.locator('.state-cutout svg.local')).toBeVisible()
    await expect(request).toContainText('14 dní')
    let petition
    await page.route('**/states/orders', route => {
      petition = route.request().postDataJSON()
      return route.fulfill({ json: { id: petition.id, action: 'restore', submitted: mine.date, result: 'filed',
        review: new Date(Date.parse(mine.date) + 8 * 86400000).toISOString().slice(0, 10) } })
    }, { times: 1 })
    await request.locator('button[type=submit]').click()
    await expect.poll(() => petition).toMatchObject({
      action: 'restore', region: 'CZ-64', stateId: receipt.stateId, mandate: cabinet.office.leader.mandate,
    })
    expect(petition.target).toBeUndefined()
    const waiting = structuredClone(exile)
    Object.assign(waiting.cabinet.powers[0], {
      obstacle: 'Od vyřízení předchozí žádosti musí uplynout 90 dnů.', nextRequestOn: '2000-06-05',
    })
    officeView = waiting
    await panel.locator('.state-reload').click()
    await expect(request).toContainText('Další možné podání · 5. 6. 2000')
    await expect(request.locator('button[type=submit]')).toHaveCount(0)
    const ended = structuredClone(exile)
    Object.assign(ended.cabinet.state, { status: 'Dissolved', dissolvedOn: mine.date })
    ended.cabinet.frontier = { districts: [], borders: [] }
    ended.cabinet.powers = []
    officeView = ended
    await panel.locator('.state-reload').click()
    await expect(panel.getByTestId('dissolved-state')).toBeVisible()
    await expect(panel.locator('.state-office-banner')).toContainText('Datum zániku')
    await expect(panel.locator('.state-office-banner')).not.toContainText('Politický kapitál')
    await expect(panel.locator('[data-section=actions]')).toHaveCount(0)
    await panel.locator('[data-section=diplomacy]').click()
    await expect(panel.locator('.state-relations')).toContainText('Poslední stav uznání')
    await expect(panel.getByTestId('recognition-map')).toHaveCount(0)
    await panel.getByRole('button', { name: 'Území', exact: true }).click()
    await expect(panel.locator('.state-relations')).toContainText('Státu už nepatří žádné území.')
    await expect(panel.locator('.state-relations table')).toHaveCount(0)
    await expect(panel.locator('.state-relations button', { hasText: 'Zakládající region · Praha' })).toBeVisible()
    expect(await panel.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
    expect(error).toEqual([])
  } finally { await guest.close() }
})
