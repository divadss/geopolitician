import { randomUUID } from 'node:crypto'
import { expect, test } from '@playwright/test'
import { fixtureSignIn } from './identity-fixture.mjs'

test('signs in, grants credits once per day and restricts world controls and account listings', async ({ browser, baseURL, page, request }) => {
  const world = '/api/v1/worlds/world-2000'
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
    await guestPage.goto('/')
    await guestPage.getByRole('button', { name: 'Sign in', exact: true }).click()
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

    const admin = await (await request.get(sessionUrl)).json()
    expect(admin.isAdministrator).toBe(true)
    expect((await request.post(commands, { data: cmd('speed') })).status()).toBe(400)
    const opening = await (await request.get(world)).json()
    const adminHeaders = { 'X-WorldSim-CSRF': admin.csrfToken }
    const speed = opening.speed === 6 ? 1 : 6
    const allowed = await request.post(commands, { data: { ...cmd('speed'), speed }, headers: adminHeaders })
    expect(allowed.ok()).toBe(true)
    expect((await (await request.get(world)).json()).speed).toBe(speed)
    expect((await request.post(commands, { data: { ...cmd('speed'), speed: opening.speed }, headers: adminHeaders })).ok()).toBe(true)
    await page.goto('/')
    await expect(page.getByRole('combobox', { name: 'Simulation speed' })).toBeVisible()
    await page.getByRole('button', { name: 'Account and credits' }).click()
    await page.getByRole('button', { name: 'Manage accounts' }).click()
    const directory = page.getByRole('region', { name: 'Accounts and credits' })
    await expect(directory.getByRole('row', { name: /Test Player.*100/ })).toBeVisible()
    await expect(directory.getByRole('row', { name: /Test Administrator.*100/ })).toBeVisible()
  } finally {
    await visitor.close()
  }
})
