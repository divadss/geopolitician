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
  both: { port: 5088, days: 250 }, support: { port: 5089, days: 300 }, cabinets: { port: 5090, days: 600 },
  veto: { port: 5091, days: 450 },
}
if (!Object.hasOwn(variants, mode)) throw Error('Unknown experiment. Choose ' + Object.keys(variants).join(', '))
const { port, days } = variants[mode]
const timeout = Number(process.env.WORLDSIM_TEST_STARTUP_MS) || 30_000
const local = fileURLToPath(new URL('../../.local/', import.meta.url))
const output = local + 'coalition-' + [from, to, mode].join('-')
const baseURL = 'http://127.0.0.1:' + port
const storageState = local + 'admin-' + randomUUID() + '.json'
const base = '/api/v1/worlds/world-2000'
const stop = await startServer({ projects: [{ use: { baseURL, storageState } }] }, async (root, path, creditUtc) => {
  await promisify(execFile)('dotnet', ['run', '-c', 'Release', '--no-build', '--file', 'scripts/coalition-player-account.cs', '--', path, String(days), creditUtc],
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
    page.setDefaultTimeout(timeout)
    await useBasemapOnly(page)
    await page.goto('/')
  }
  async function advance(button) {
    const received = clock.waitForResponse(r => r.url().endsWith(base + '/commands'), { timeout: Math.max(90_000, timeout) })
    await clock.getByRole('button', { name: button, exact: true }).click()
    const result = await received
    expect(result.ok()).toBe(true)
    return (await result.json()).date
  }
  const history = []
  const purchases = []
  const security = (country = from) => read(base + '/security?territory=' + country)
  const initial = (await security()).relationships.find(r => r.countryId === to)
  console.log('Opening', from, to, initial)
  const observe = async date => {
    const episode = (await security()).episodes.find(e => e.initiator === from && [e.sideA, e.sideB].includes(to) && e.start >= '2000-01-01')
    const partners = episode?.partners ?? []
    const active = partners.filter(p => !p.leftOn).map(p => p.countryId)
    const snapshot = { date, id: episode?.id, start: episode?.start, end: episode?.end, partners, refusals: episode?.refusals ?? [],
      direct: episode?.chronicle?.participants ?? [], firstContact: episode?.chronicle?.firstContact }
    history.push(snapshot)
    console.log(date, episode?.start ?? 'no declaration', episode?.end ?? '', 'partners', active.length, active.join(' '), 'direct', snapshot.direct.length)
    await writeFile(output + '.json', JSON.stringify({ from, to, initial, purchases, history }, null, 2))
  }
  async function change(country, target, partner = to) {
    await player.getByRole('combobox', { name: 'Explore country' }).selectOption(country)
    await player.getByRole('button', { name: 'Diplomacy', exact: true }).click()
    const relations = player.getByRole('region', { name: 'Bilateral relations' })
    await relations.getByRole('searchbox').fill(partner)
    // A code can also match part of a name (RUS, Belarus, Cyprus).
    const other = (await security(country)).relationships.find(r => r.countryId === partner)
    await relations.getByRole('button', { name: 'Change opinion of ' + other.country, exact: true }).click()
    const editor = relations.locator('.stat-editor')
    await editor.getByRole('textbox').fill(String(target))
    if (target === -100) await editor.getByRole('checkbox').check()
    else await expect(editor.locator('b')).toBeVisible({ timeout })
    if (!purchases.length) await advance('Play')
    const paid = player.waitForResponse(r => r.url().endsWith(base + '/interventions') && r.request().method() === 'POST')
    await editor.getByRole('button', { name: /^Confirm for / }).click()
    const result = await paid
    expect(result.ok()).toBe(true)
    const receipt = await result.json()
    expect(receipt.order).toMatchObject({ country, partner, metric: 'opinion', confirmWar: target === -100 })
    expect(receipt.changes[0].after).toBe(target)
    purchases.push({ country, partner, date: receipt.date, credits: receipt.order.credits, ...receipt.changes[0] })
    console.log('Purchase', purchases.at(-1))
    await editor.getByRole('button', { name: 'Done' }).click()
  }
  async function increaseSupport(country, credits, expected) {
    await player.getByRole('combobox', { name: 'Explore country' }).selectOption(country)
    await player.getByRole('button', { name: 'Overview', exact: true }).click()
    await player.locator('.government-overview [data-metric="support"]').click()
    const dialog = player.locator('dialog.influence[open]')
    await dialog.getByLabel('Credits', { exact: true }).fill(String(credits))
    // Large changes are rounded to tenths in the compact preview.
    if (credits >= 10_000) {
      await expect(dialog.locator('.change b')).toHaveText(Number(expected).toFixed(1), { timeout })
      await dialog.getByRole('button', { name: 'More decimals' }).click()
    }
    await expect(dialog.locator('.change b')).toContainText(expected, { timeout })
    const paid = player.waitForResponse(r => r.url().endsWith(base + '/interventions') && r.request().method() === 'POST')
    await dialog.getByRole('button', { name: /^Confirm for / }).click()
    const result = await paid
    expect(result.ok()).toBe(true)
    const receipt = await result.json()
    expect(receipt.order).toMatchObject({ country, metric: 'support', credits })
    expect(receipt.changes[0].after).toBeCloseTo(Number(expected), 2)
    purchases.push({ country, date: receipt.date, credits: receipt.order.credits, ...receipt.changes[0] })
    console.log('Purchase', purchases.at(-1))
    await dialog.getByRole('button', { name: 'Close', exact: true }).click()
  }
  const invite = mode === 'cabinets' || mode === 'veto'
  const mandate = mode === 'support' || invite
  const bilateral = mode === 'both' || mandate
  if (bilateral) await change(to, -80, from)
  if (invite) {
    await change('BLR', -99)
    if (mode === 'cabinets') await increaseSupport('BLR', 20_000, '68.26')
    else await increaseSupport('BLR', 5000, '53.26')
  }
  if (mandate) await increaseSupport(from, 5000, '45.84')
  if (mode !== 'control') await change(from, -100)
  else await advance('Play')
  await observe(await advance('Pause'))
  for (let day = 0; day < 5; day++) await observe(await advance('+1 day'))
  for (let month = 0; month < 3; month++) await observe(await advance('Next month'))
  const payments = await read(base + '/interventions/mine')
  expect(payments.length).toBe(purchases.length)
  expect((await read('/api/v1/session')).account.credits).toBe(account.credits - purchases.reduce((sum, p) => sum + p.credits, 0))
  expect(history.at(-1).date).toBe('2000-04-01')
  if (mandate) {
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
    if (mode === 'veto') {
      expect(members.has('BLR')).toBe(false)
      const refusal = wars[0].refusals.find(r => r.countryId === 'BLR')
      expect(refusal).toEqual({ countryId: 'BLR', ally: from, on: wars[0].start, reason: 'Deployment authorization denied' })
    }
    expect(last.firstContact >= last.start && last.firstContact <= last.date).toBe(true)
    expect(members.has('CZE')).toBe(true)
    // Joining the coalition alone does not establish direct participation.
    for (const id of [from, to, 'KOR', 'AUS']) expect(last.direct).toContain(id)
    expect(last.direct.some(id => ['CZE', 'DEU', 'FRA', 'GBR', 'POL'].includes(id))).toBe(true)
    expect(last.direct.every(id => [from, to].includes(id) || last.partners.some(p => p.countryId === id))).toBe(true)
    const coalition = player.getByRole('region', { name: 'War coalitions' }).locator('.war-coalitions')
      .filter({ hasText: initial.country }).first()
    await coalition.locator('summary').first().click()
    await expect(coalition.locator('tbody tr')).toHaveCount(wars.at(-1).partners.length, { timeout })
    await player.setViewportSize({ width: 1850, height: 2450 })
    await player.getByRole('button', { name: 'Preferences', exact: true }).click()
    await player.getByRole('dialog').getByLabel('Language').selectOption('cs')
    await player.keyboard.press('Escape')
    const report = player.locator('.war-coalitions[open]').first()
    await expect(report).toContainText('Doložená přímá účast', { timeout })
    if (mode === 'veto') {
      const refusals = report.locator('.coalition-refusals')
      await refusals.locator('summary').click()
      await expect(refusals).toContainText('Nasazení vojska nebylo schváleno', { timeout })
    }
    await report.evaluate(el => el.scrollIntoView({ block: 'center', behavior: 'instant' }))
    await report.screenshot({ path: output + '.png', animations: 'disabled' })
  } else expect(history.some(h => h.id)).toBe(false)
} finally {
  await browser?.close()
  await stop()
}
