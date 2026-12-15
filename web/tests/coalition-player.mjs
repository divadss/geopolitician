// Opt-in experiment. All changes to the game go through visible controls.
import { chromium, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { execFile } from 'node:child_process'
import { promisify } from 'node:util'
import { writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { fixtureSignIn } from './identity-fixture.mjs'
import { useBasemapOnly } from './map-fixture.mjs'
import startServer from './start-server.mjs'

const from = 'RUS', to = 'USA'
const mode = process.argv[2] ?? 'player'
const variants = {
  player: { port: 5086, days: 200 }, control: { port: 5087, days: 200 },
  both: { port: 5088, days: 250 }, support: { port: 5089, days: 300 }, cabinets: { port: 5090, days: 350 },
}
if (!Object.hasOwn(variants, mode)) throw Error('Unknown experiment. Choose ' + Object.keys(variants).join(', '))
const { port, days } = variants[mode]
const local = fileURLToPath(new URL('../../.local/', import.meta.url))
const output = local + 'coalition-' + [from, to, mode].join('-')
const baseURL = 'http://127.0.0.1:' + port
const storageState = local + 'admin-' + randomUUID() + '.json'
const base = '/api/v1/worlds/world-2000'
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] }, async (root, path) => {
  await promisify(execFile)('dotnet', ['run', '-c', 'Release', '--no-build', '--file', 'scripts/coalition-player-account.cs', '--', path, String(days)],
    { cwd: root, windowsHide: true })
})
let browser
try {
  browser = await chromium.launch({ channel: process.env.WORLDSIM_BROWSER_CHANNEL || undefined,
    args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] })
  const clock = await browser.newPage({ baseURL, storageState })
  const player = await browser.newPage({ baseURL, viewport: { width: 1440, height: 1000 } })
  await fixtureSignIn(player.request, 'reader')
  const read = async url => {
    const response = await player.request.get(url)
    if (!response.ok()) throw Error(url + ' returned ' + response.status())
    return response.json()
  }
  const account = (await read('/api/v1/session')).account
  expect(account.credits).toBe(days * 100)
  for (const page of [clock, player]) {
    page.setDefaultTimeout(30000)
    await useBasemapOnly(page)
    await page.goto('/')
  }
  async function advance(button) {
    const received = clock.waitForResponse(r => r.url().endsWith(base + '/commands'), { timeout: 90000 })
    await clock.getByRole('button', { name: button, exact: true }).click()
    const result = await received
    expect(result.ok()).toBe(true)
    return (await result.json()).date
  }
  const history = []
  const purchases = []
  const security = () => read(base + '/security?territory=' + from)
  const initial = (await security()).relationships.find(r => r.countryId === to)
  console.log('Opening', from, to, initial)
  const observe = async date => {
    const episode = (await security()).episodes.find(e => e.initiator === from && [e.sideA, e.sideB].includes(to) && e.start >= '2000-01-01')
    const partners = episode?.partners ?? []
    const active = partners.filter(p => !p.leftOn).map(p => p.countryId)
    const snapshot = { date, id: episode?.id, start: episode?.start, end: episode?.end, partners,
      direct: episode?.chronicle?.participants ?? [], firstContact: episode?.chronicle?.firstContact }
    history.push(snapshot)
    console.log(date, episode?.start ?? 'no declaration', episode?.end ?? '', 'partners', active.length, active.join(' '), 'direct', snapshot.direct.length)
    await writeFile(output + '.json', JSON.stringify({ from, to, initial, purchases, history }, null, 2))
  }
  async function change(country, target) {
    await player.getByRole('combobox', { name: 'Explore country' }).selectOption(country)
    await player.getByRole('button', { name: 'Diplomacy', exact: true }).click()
    const relations = player.getByRole('region', { name: 'Bilateral relations' })
    await relations.getByRole('searchbox').fill(to)
    await relations.getByRole('button', { name: /^Change opinion of / }).click()
    const editor = relations.locator('.stat-editor')
    await editor.getByRole('textbox').fill(String(target))
    if (target === -100) await editor.getByRole('checkbox').check()
    else await expect(editor.locator('b')).toBeVisible({ timeout: 15000 })
    if (!purchases.length) await advance('Play')
    const paid = player.waitForResponse(r => r.url().endsWith(base + '/interventions') && r.request().method() === 'POST')
    await editor.getByRole('button', { name: /^Confirm for / }).click()
    const result = await paid
    expect(result.ok()).toBe(true)
    const receipt = await result.json()
    expect(receipt.order).toMatchObject({ country, partner: to, metric: 'opinion', confirmWar: target === -100 })
    expect(receipt.changes[0].after).toBe(target)
    purchases.push({ country, date: receipt.date, credits: receipt.order.credits, ...receipt.changes[0] })
    console.log('Purchase', purchases.at(-1))
    await editor.getByRole('button', { name: 'Done' }).click()
  }
  async function increaseSupport(country) {
    await player.getByRole('combobox', { name: 'Explore country' }).selectOption(country)
    await player.getByRole('button', { name: 'Overview', exact: true }).click()
    await player.locator('.government-overview [data-metric="support"]').click()
    const dialog = player.locator('dialog.influence[open]')
    await dialog.getByLabel('Credits', { exact: true }).fill('5000')
    await expect(dialog.locator('.change')).toContainText(country === 'RUS' ? '45.84' : '53.26')
    const paid = player.waitForResponse(r => r.url().endsWith(base + '/interventions') && r.request().method() === 'POST')
    await dialog.getByRole('button', { name: /^Confirm for / }).click()
    const result = await paid
    expect(result.ok()).toBe(true)
    const receipt = await result.json()
    expect(receipt.order).toMatchObject({ country, metric: 'support', credits: 5000 })
    purchases.push({ country, date: receipt.date, credits: receipt.order.credits, ...receipt.changes[0] })
    console.log('Purchase', purchases.at(-1))
    await dialog.getByRole('button', { name: 'Close', exact: true }).click()
  }
  if (['both', 'support', 'cabinets'].includes(mode)) await change('BLR', -99)
  if (mode === 'cabinets') await increaseSupport('BLR')
  if (mode === 'support' || mode === 'cabinets') await increaseSupport('RUS')
  if (mode !== 'control') await change(from, -100)
  else await advance('Play')
  await observe(await advance('Pause'))
  for (let day = 0; day < 5; day++) await observe(await advance('+1 day'))
  for (let month = 0; month < 3; month++) await observe(await advance('Next month'))
  const payments = await read(base + '/interventions/mine')
  expect(payments.length).toBe(purchases.length)
  expect((await read('/api/v1/session')).account.credits).toBe(account.credits - purchases.reduce((sum, p) => sum + p.credits, 0))
  expect(history.at(-1).date).toBe('2000-04-01')
  if (mode !== 'control') {
    const wars = history.filter(h => h.id)
    expect(wars.length).toBeGreaterThan(0)
    expect(new Set(wars.map(h => h.id)).size).toBe(1)
    const last = history.at(-1)
    expect(last.id).toBe(wars[0].id)
    expect(last.end).toBeFalsy()
    const members = new Set([from, to, ...last.partners.filter(p => !p.leftOn).map(p => p.countryId)])
    expect(members.size).toBeGreaterThan(10)
    expect(last.direct.length).toBeGreaterThan(10)
    expect(last.partners.some(p => p.on > last.start)).toBe(true)
    if (mode === 'cabinets') {
      expect(last.partners).toContainEqual(expect.objectContaining({ countryId: 'BLR', ally: from, jointDeclaration: true }))
    }
    if (mode === 'player' || mode === 'cabinets') {
      for (const id of ['USA', 'CZE', 'KOR', 'AUS']) expect(last.direct).toContain(id)
      const coalition = player.getByRole('region', { name: 'War coalitions' }).locator('.war-coalitions')
        .filter({ hasText: initial.country }).first()
      await coalition.locator('summary').first().click()
      await expect(coalition.locator('tbody tr')).toHaveCount(wars.at(-1).partners.length, { timeout: 20000 })
      await player.setViewportSize({ width: 1850, height: 2450 })
      await player.getByRole('button', { name: 'Preferences', exact: true }).click()
      await player.getByRole('dialog').getByLabel('Language').selectOption('cs')
      await player.keyboard.press('Escape')
      const report = player.locator('.war-coalitions[open]').first()
      await expect(report).toContainText('Doložená přímá účast', { timeout: 10000 })
      await report.evaluate(el => el.scrollIntoView({ block: 'center', behavior: 'instant' }))
      await report.screenshot({ path: output + '.png', animations: 'disabled' })
    }
  } else expect(history.some(h => h.id)).toBe(false)
} finally {
  await browser?.close()
  await stop()
}
