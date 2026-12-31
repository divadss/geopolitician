import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { useBasemapOnly } from './map-fixture.mjs'
import { fixtureSignIn } from './identity-fixture.mjs'

test('the Google icon starts sign-in from the Czech account dialog', async ({ page }) => {
  await page.context().clearCookies()
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  const signIn = '/api/v1/session/sign-in/Google'
  await page.route(signIn, route => route.fulfill({ status: 204 }))
  await page.goto('/')
  await page.getByRole('button', { name: 'Přihlásit se', exact: true }).click()
  const link = page.getByRole('link', { name: 'Pokračovat přes Google', exact: true })
  await expect(link).toHaveAttribute('href', signIn)
  const icon = link.locator('img')
  await expect(icon).toBeVisible()
  await expect.poll(() => icon.evaluate(image => image.naturalWidth)).toBeGreaterThan(0)
  await Promise.all([page.waitForRequest(signIn), icon.click()])
})

test('shows local Google setup with the current port only when the server offers it', async ({ page, baseURL }) => {
  let localSignInSetup = true
  await page.route('**/api/v1/session', route => route.fulfill({
    json: { account: null, providers: [], isAdministrator: false, csrfToken: null, localSignInSetup },
  }))
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  const signIn = page.getByRole('button', { name: 'Přihlásit se', exact: true })
  await signIn.click()
  const dialog = page.getByRole('dialog', { name: 'Přihlásit se' })
  await expect(dialog.getByText(baseURL + '/signin-google', { exact: true })).toBeVisible()
  await expect(dialog.getByText('./scripts/configure-google.ps1 -Origin ' + baseURL)).toBeVisible()
  await expect(dialog.getByRole('link')).toHaveAttribute('href', 'https://console.cloud.google.com/auth/clients')
  await dialog.getByRole('button', { name: 'Zavřít panel účtu' }).click()
  localSignInSetup = false
  await signIn.click()
  await expect(dialog.getByText(/Přihlášení není dostupné/)).toBeVisible()
  await expect(dialog.getByRole('link')).toHaveCount(0)
})

test('signs in, grants credits once per day and restricts world controls and account listings', async ({ browser, baseURL, page, request }) => {
  test.setTimeout(90000)
  const world = '/api/v1/worlds/world-2000'
  const performance = '/api/v1/admin/performance'
  const adminDirectory = '/api/v1/admin/accounts'
  const sessionUrl = '/api/v1/session'
  const commands = world + '/commands'
  const cmd = kind => ({ id: randomUUID(), kind, ...(kind === 'speed' ? { speed: 6 } : {}) })
  const visitor = await browser.newContext({ baseURL, storageState: { cookies: [], origins: [] } })
  try {
    const guestPage = await visitor.newPage()
    expect((await visitor.request.get(world)).ok()).toBe(true)
    expect((await visitor.request.post(commands, { data: cmd('pause') })).status()).toBe(401)
    expect((await visitor.request.get(adminDirectory)).status()).toBe(401)
    expect((await visitor.request.get(performance)).status()).toBe(401)
    const missing = adminDirectory + '/' + randomUUID() + '/spending'
    expect((await visitor.request.get(missing)).status()).toBe(401)
    const dataUpdate = { expectedCredits: 100, credits: 500 }
    expect((await visitor.request.post(adminDirectory + '/' + randomUUID() + '/credits', { data: dataUpdate })).status()).toBe(401)
    await useBasemapOnly(guestPage)
    await guestPage.goto('/')
    await guestPage.getByRole('button', { name: 'Sign in', exact: true }).click()
    expect((await (await visitor.request.get(sessionUrl)).json()).localSignInSetup).toBe(false)
    await expect(guestPage.getByRole('link', { name: 'Continue with Test provider' })).toBeVisible()
    await expect(guestPage.getByRole('combobox', { name: 'Simulation speed' })).toHaveCount(0)
    for (const [provider, host] of Object.entries({
      Google: 'accounts.google.com', Facebook: 'www.facebook.com',
      Microsoft: 'login.microsoftonline.com', GitHub: 'github.com',
    })) {
      await expect(guestPage.getByRole('link', { name: 'Continue with ' + provider, exact: true })).toBeVisible()
      const challenge = await visitor.request.get(sessionUrl + '/sign-in/' + provider, { maxRedirects: 0 })
      expect(challenge.status()).toBe(302)
      const redirect = new URL(challenge.headers().location)
      expect(redirect.host).toBe(host)
      expect(redirect.searchParams.get('redirect_uri')).toBe(baseURL + '/signin-' + provider.toLowerCase())
    }

    await fixtureSignIn(visitor.request, 'reader')
    const first = await (await visitor.request.get(sessionUrl)).json()
    expect(first.account).toMatchObject({ name: 'Test Player', credits: 100 })
    expect(first.isAdministrator).toBe(false)
    expect(first.creditTimeZone).toBe('Europe/Prague')
    const headers = { 'X-WorldSim-CSRF': first.csrfToken }
    for (const kind of ['pause', 'play', 'step', 'month', 'speed']) {
      expect((await visitor.request.post(commands, { data: cmd(kind), headers })).status()).toBe(403)
    }
    expect((await visitor.request.get(adminDirectory)).status()).toBe(403)
    expect((await visitor.request.get(performance)).status()).toBe(403)
    const historyUrl = adminDirectory + '/' + first.account.id + '/spending'
    const creditsUrl = adminDirectory + '/' + first.account.id + '/credits'
    expect((await visitor.request.post(creditsUrl, { data: dataUpdate, headers })).status()).toBe(403)
    expect((await visitor.request.get(historyUrl)).status()).toBe(403)
    expect((await visitor.request.get(missing)).status()).toBe(403)
    expect((await request.get(missing)).status()).toBe(404)
    expect((await request.get(historyUrl + '?before=0')).status()).toBe(400)
    expect((await request.get(adminDirectory + '?search=' + 'x'.repeat(121))).status()).toBe(400)
    const empty = await request.get(historyUrl)
    expect(empty.headers()['cache-control']).toContain('no-store')
    const data = await empty.json()
    expect(data.account).toMatchObject({ credits: 100, totalGranted: 100, totalSpent: 0, purchaseCount: 0 })
    expect(data.account).not.toHaveProperty('providerSubject')
    expect(data.payments).toEqual([])
    expect((await visitor.request.post(sessionUrl + '/sign-out')).status()).toBe(400)
    expect((await visitor.request.post(sessionUrl + '/sign-out', { headers })).status()).toBe(204)
    expect((await (await visitor.request.get(sessionUrl)).json()).account).toBeNull()
    await fixtureSignIn(visitor.request, 'reader')
    const repeat = await (await visitor.request.get(sessionUrl)).json()
    expect(repeat.account).toMatchObject({ id: first.account.id, credits: 100 })
    await guestPage.reload()
    await guestPage.getByRole('button', { name: 'Account and credits' }).click()
    await expect(guestPage.getByRole('dialog', { name: 'Account' }).getByText('100', { exact: true })).toBeVisible()
    await expect(guestPage.getByRole('button', { name: 'Manage accounts' })).toHaveCount(0)
    await expect(guestPage.getByRole('button', { name: 'Server performance' })).toHaveCount(0)

    await guestPage.close()
    const admin = await (await request.get(sessionUrl)).json()
    expect(admin.isAdministrator).toBe(true)
    expect((await request.post(commands, { data: cmd('speed') })).status()).toBe(400)
    const opening = await (await request.get(world)).json()
    const adminHeaders = { 'X-WorldSim-CSRF': admin.csrfToken }
    expect((await request.post(creditsUrl, { data: dataUpdate })).status()).toBe(400)
    for (const data of [{ expectedCredits: 100 }, { credits: 1 }, ...[-1, 0.5, 1e12].map(credits => ({ ...dataUpdate, credits }))]) {
      expect((await request.post(creditsUrl, { data, headers: adminHeaders })).status()).toBe(400)
    }
    expect((await request.post(adminDirectory + '/' + randomUUID() + '/credits', { data: dataUpdate, headers: adminHeaders })).status()).toBe(404)
    const speed = opening.speed === 6 ? 1 : 6
    const allowed = await request.post(commands, { data: { ...cmd('speed'), speed }, headers: adminHeaders })
    expect(allowed.ok()).toBe(true)
    expect((await (await request.get(world)).json()).speed).toBe(speed)
    expect((await request.post(commands, { data: { ...cmd('speed'), speed: opening.speed }, headers: adminHeaders })).ok()).toBe(true)
    await useBasemapOnly(page)
    await page.goto('/')
    await expect(page.getByRole('combobox', { name: 'Simulation speed' })).toBeVisible()
    await page.getByRole('button', { name: 'Account and credits' }).click()
    const [stats] = await Promise.all([
      page.waitForResponse(response => new URL(response.url()).pathname === performance),
      page.getByRole('button', { name: 'Server performance' }).click(),
    ])
    expect(stats.ok()).toBe(true)
    await expect(page.getByText('Live connections', { exact: true })).toBeVisible()
    expect(stats.headers()['cache-control']).toContain('no-store')
    const report = await stats.json()
    expect(report.worlds.map(w => w.scenarioId)).toContain('world-2000')
    expect(report.residentBytes).toBeGreaterThan(0)
    expect(report.timings.some(t => t.name === 'projection' && t.count > 0 && t.p95 >= t.median)).toBe(true)
    await page.getByRole('button', { name: /My account/ }).click()
    const directory = page.getByRole('region', { name: 'Accounts and credits' })
    // Each search, including clearing the form, replaces the previous page.
    // Wait for that specific response before checking the rendered rows.
    async function loadAccounts(query, action) {
      const [response] = await Promise.all([
        page.waitForResponse(response => {
          const url = new URL(response.url())
          return url.pathname === adminDirectory && url.searchParams.get('search') === query
        }),
        action(),
      ])
      expect(response.ok()).toBe(true)
      const result = await response.json()
      await expect(directory).toHaveAttribute('aria-busy', 'false', { timeout: 15_000 })
      return result.accounts
    }
    await loadAccounts('', () => page.getByRole('button', { name: 'Manage accounts' }).click())
    await expect(directory.getByRole('row', { name: /Test Player.*100/ })).toBeVisible()
    await expect(directory.getByRole('row', { name: /Test Administrator.*100/ })).toBeVisible()
    const search = directory.getByRole('searchbox')
    async function findAccounts(query) {
      await search.fill(query)
      return loadAccounts(query, () => search.press('Enter'))
    }
    expect(await findAccounts('nobody')).toEqual([])
    await expect(directory.getByText('No accounts found.')).toBeVisible()
    expect((await findAccounts('test player')).map(account => account.name)).toEqual(['Test Player'])
    await expect(directory.getByRole('row', { name: /Test Player/ })).toBeVisible()
    await expect(directory.getByText('Test Administrator')).toHaveCount(0)
    await directory.getByRole('button', { name: 'Credits and spending' }).click()
    const spending = page.getByRole('region', { name: 'Credits and spending' })
    await expect(spending.getByText('No credits spent yet.')).toBeVisible({ timeout: 15_000 })
    const balance = spending.getByLabel('New available balance')
    const save = spending.getByRole('button', { name: 'Save balance' })
    await expect(balance).toHaveValue('100')
    await expect(save).toBeDisabled()
    await balance.fill('0')
    expect((await request.post(creditsUrl, { data: dataUpdate, headers: adminHeaders })).ok()).toBe(true)
    await save.click()
    await expect(spending.getByRole('alert')).toContainText('The balance changed')
    await expect(balance).toHaveValue('500')
    await balance.fill('0')
    await save.click()
    await expect(spending.getByText('Balance updated.')).toBeVisible()
    expect((await (await visitor.request.get(sessionUrl)).json()).account.credits).toBe(0)
    expect((await (await request.get(historyUrl)).json()).account).toMatchObject({
      credits: 0, totalGranted: 100, totalAdjusted: -100, totalSpent: 0, purchaseCount: 0,
    })
    await loadAccounts('test player', () => spending.getByRole('button', { name: /All accounts/ }).click())
    await expect(search).toHaveValue('test player')
    await loadAccounts('', () => directory.getByRole('button', { name: 'Clear search' }).click())
    await expect(directory.getByText('Test Administrator')).toBeVisible()
    await directory.getByRole('row', { name: /Test Administrator/ }).getByRole('button', { name: 'Credits and spending' }).click()
    await expect(balance).toHaveValue('100')
    for (const amount of ['250', '100']) {
      await balance.fill(amount)
      await save.click()
      await expect(page.getByRole('button', { name: 'Account and credits' })).toContainText(amount)
    }
  } finally {
    await visitor.close()
  }
})

test('account groups player and administrator actions and restores focus on a small screen', async ({page}) => {
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1',
    JSON.stringify({language:'cs', theme:'light', scale:125, tourDone:true})))
  await page.setViewportSize({width:320,height:568})
  await page.goto('/')
  const trigger = page.locator('.account-trigger')
  await trigger.click()
  const account = page.locator('.account-dialog')
  await expect(account.locator('.account-identity b')).toBeVisible()
  await expect(account.locator('.account-wallet time')).toHaveAttribute('datetime', /^\d{4}-\d\d-\d\dT/)
  const actions = account.locator('.account-actions')
  await expect(actions.getByRole('button',{name:'Můj stát'})).toBeInViewport({ratio:1})
  await expect(actions.getByRole('button',{name:'Moje útraty'})).toBeInViewport({ratio:1})
  const directory = account.locator('[data-account-page=directory]')
  await directory.click()
  await expect(account.locator('.directory')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(directory).toBeFocused()
  await account.locator('.account-technical summary').click()
  await account.evaluate(el => el.scrollTop = el.scrollHeight)
  await expect(account.locator('.account-technical code')).toBeInViewport()
  await expect(account.getByRole('button', {name:'Zavřít panel účtu'})).toBeInViewport({ratio:1})
  expect(await account.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await page.keyboard.press('Escape')
  await expect(account).toBeHidden()
  await expect(trigger).toBeFocused()
})
