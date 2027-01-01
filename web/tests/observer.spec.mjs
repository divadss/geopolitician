import { expect, test } from '@playwright/test'
import { chooseAdditionalSection, expandSection } from './territory-fixture.mjs'
import { mercatorY, projectWorldPoint, useBasemapOnly } from './map-fixture.mjs'
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { activitySize, armyBadges, hubLimit, siteRanks, terminalRanks } from '../src/map-scale.ts'
import { visibleNames } from '../src/map-labels.ts'
import { economicSeries, matchingMonths } from '../src/economic-series.ts'
import { tradeContents, tradeShipments } from '../src/trade-shipments.ts'
import { valueRanks } from '../src/value-ranking.ts'
import { terminalLinks } from '../src/terminal-movements.ts'
import { mergeView } from '../src/live-view.ts'
import { equipmentNames, equipmentTypeNames } from '../src/equipment.ts'
import { equipmentPlate } from '../src/equipment-icons.ts'
import { territoryAnchors } from '../territory-anchors.mjs'

const tileResponse = name => response => response.ok() && new URL(response.url()).pathname.startsWith('/maps/tiles/' + name + '/')
const mapResponse = name => response => response.ok() && new URL(response.url()).pathname === '/maps/' + name
const commandTokens = new WeakMap()

async function postCommand(request, url, data) {
  if (!commandTokens.has(request)) {
    const response = await request.get('/api/v1/session')
    expect(response.ok()).toBeTruthy()
    const session = await response.json()
    expect(session.isAdministrator).toBe(true)
    commandTokens.set(request, session.csrfToken)
  }
  // A cold calendar close includes the first complete world save and JIT.
  // Never retry a state-changing request when the renderer is under load.
  return request.post(url + '/commands', {
    data, headers: { 'X-WorldSim-CSRF': commandTokens.get(request) },
    timeout: data.kind === 'month' ? 45_000 : undefined,
  })
}

async function expectNoDataSources(panel) {
  // Include closed disclosures and tooltip text, not just the visible rows.
  await expect(panel.locator('a[href]')).toHaveCount(0)
  const copy = await panel.evaluate(root => [
    root.textContent,
    ...[...root.querySelectorAll('[title],[aria-label]')].flatMap(el => [el.title, el.getAttribute('aria-label')]),
  ].join(' '))
  expect(copy).not.toMatch(/https?:\/\/|world bank|eurostat|český statistický úřad|world population prospects|\b(WDI|BGS|USGS)\b|regional source|opening sources|výchozí zdroje|regionální zdroj|contemporary UN report|the NBS reports?\b/i)
}

function openMandates(scope) {
  return expandSection(scope.locator('details').filter({ hasText: 'Elections and mandates' }))
}

test('finds both directions of opening diplomacy for every country', async ({ page, request }) => {
  const world = '/api/v1/worlds/world-2000'
  const [snapshot, diplomacy, atlas] = await Promise.all([
    request.get(world + '?date=2000-01-01').then(response => response.json()),
    request.get(world + '/security?territory=CZE&date=2000-01-01').then(response => response.json()),
    request.get(world + '/security?territory=CZE&date=2000-01-01&view=relationships').then(response => response.json()),
  ])
  expect(atlas).toEqual({ date: diplomacy.date, revision: diplomacy.revision, countryId: 'CZE', relationships: diplomacy.relationships })
  expect(diplomacy.relationships).toHaveLength(snapshot.countries.length - 1)
  expect(diplomacy.relationships).toContainEqual({ countryId: 'SVK', country: 'Slovakia', towardPartner: 74, fromPartner: 77 })
  expect(diplomacy.relationships).toContainEqual(expect.objectContaining({ countryId: 'NZL' }))

  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const influence = page.locator('details').filter({ has: page.getByText('Influence and regional tensions', { exact: false }) }).last()
  await influence.locator('summary').first().click()
  await expect(influence.getByText('Openness to integration')).toBeVisible()
  expect(diplomacy.geopolitics.reviewedOn).toBe('2000-01-01')
  const palestine = await request.get(world + '/security?territory=PSX&date=2000-01-01').then(response => response.json())
  expect(palestine.geopolitics.areas.map(area => area.name)).toEqual(expect.arrayContaining(['Gaza', 'West Bank']))
  expect(palestine.geopolitics.groups).toContainEqual(expect.objectContaining({ name: 'Hamas' }))
  const relations = page.getByRole('region', { name: 'Bilateral relations' })
  const partners = relations.getByRole('rowheader')
  const alphabetical = diplomacy.relationships.map(item => item.country).sort((a, b) => a.localeCompare(b, 'en'))
  await expect(partners).toHaveText(alphabetical.slice(0, 12))
  for (const [label, key] of [['Toward partner', 'towardPartner'], ['From partner', 'fromPartner']]) {
    const header = relations.getByRole('columnheader', { name: label })
    for (const direction of ['descending', 'ascending']) {
      await header.getByRole('button').click()
      await expect(header).toHaveAttribute('aria-sort', direction)
      const sorted = diplomacy.relationships.toSorted((a, b) =>
        (direction === 'descending' ? b[key] - a[key] : a[key] - b[key]) || a.country.localeCompare(b.country, 'en'))
      await expect(partners).toHaveText(sorted.slice(0, 12).map(item => item.country))
    }
  }
  await relations.getByRole('button', { name: 'Partner', exact: true }).click()
  await expect(partners).toHaveText(alphabetical.slice(0, 12))
  await relations.getByRole('searchbox', { name: 'Find a country' }).fill('SVK')
  await expect(relations.getByRole('row', { name: /Slovakia/ }).getByRole('cell')).toHaveText(['+74', '+77'])
  await relations.getByRole('searchbox', { name: 'Find a country' }).fill('NZL')
  await expect(relations.getByRole('row', { name: /New Zealand/ })).toBeVisible()

  await page.getByLabel('Explore region').selectOption('CZ-10')
  await chooseAdditionalSection(page, 'Diplomacy')
  const panel = page.getByRole('region', { name: 'Diplomacy' })
  await expect(panel.getByText('No diplomatic records for this region.')).toBeVisible()
  await expect(panel.getByRole('searchbox')).toHaveCount(0)
  await panel.getByText('Czechia · Bilateral relations').click()
  await panel.getByRole('searchbox').fill('SVK')
  await expect(panel.getByRole('row', { name: /Slovakia/ })).toBeVisible()
  await expect(page.getByLabel('Explore region')).toHaveValue('CZ-10')
})

test('uses the same Czech country names in the atlas, demography, sanctions and trade disputes', async ({page}) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({language:'cs',reduced:true,tourDone:true})))
  await page.route('**/world-2000/security?*',async route=>{
    const params = new URL(route.request().url()).searchParams
    if (params.get('territory') !== 'USA' || params.get('view') !== 'diplomacy') return route.continue()
    const response = await route.fetch()
    const profile = await response.json()
    const peer = 'Democratic Republic of the Congo'
    profile.trade.cases = [{ id:'example', title:'Commercial food export restriction', complainantName:peer,
      respondentName:'United States of America', counterpartId:'COD', counterpart:peer, standing:true, actions:[] }]
    profile.sanctions = [{ issuer:'United States of America', target:peer, instrument:'Staples', restrictedShare:0.1,
      record:{ id:'example', approvedOn:'2000-01-01', implementedOn:'2000-01-01' } }]
    await route.fulfill({response,json:profile})
  })
  await page.goto('/')
  const countries = page.locator('.country-picker')
  await countries.selectOption('USA')
  const home = await countries.locator('option[value=USA]').innerText()
  const peer = await countries.locator('option[value=COD]').innerText()
  expect(home).toContain('Spojené státy')
  expect(peer).toContain('Kongo')
  const rates=page.locator('.vital-rates')
  await rates.locator('summary').click()
  await expect(rates.getByRole('rowheader',{name:home,exact:true})).toBeVisible()
  await page.locator('.territory-navigation').getByRole('button',{name:'Diplomacie'}).click()
  const body=page.locator('.territory-body')
  await expect(body.getByRole('button',{name:'Obchodní spory · '+peer})).toBeVisible()
  await expect(body.getByText(home+' → '+peer+' · V platnosti',{exact:true})).toBeVisible()
  await expect(body.locator('svg[aria-label="United States–Japan Security Treaty"]')).toHaveCount(0)
})

test('shows local conflict areas and armed organizations in Czech diplomacy', async ({ page }) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('PSX')
  await page.locator('.territory-navigation').getByRole('button', { name: 'Diplomacie' }).click()
  const panel = page.locator('.territory-body')
  await panel.getByText('Vliv a regionální napětí', { exact: false }).click()
  await expect(panel.getByRole('heading', { name: 'Oblasti napětí' })).toBeVisible()
  await expect(panel.getByRole('heading', { name: 'Ozbrojené organizace' })).toBeVisible()
  await expect(panel.getByText(/^Hamás ·/)).toBeVisible()
  await expect(panel.getByText(/Kontrola sporného území/).first()).toBeVisible()

  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('COD')
  await page.locator('.territory-navigation').getByRole('button', { name: 'Diplomacie' }).click()
  const congo = panel.locator('.security-relation').filter({ hasText: 'Druhá válka v Kongu' })
  await expect(congo.getByText(/Obnovit civilní správu a zajistit stažení/)).toBeVisible()
  await expect(congo.getByText(/Vyjednat bezpečnostní záruky pro region/)).toBeVisible()
  await expect(congo.getByText(/Přesné datum není známo/)).toBeVisible()
})

test('distinguishes reserves offshore from deployed groups and pages same-day incidents', async ({ page }) => {
  test.setTimeout(120_000)
  await useBasemapOnly(page)
  const overseas = Array.from({ length: 544 }, (_, i) => ({
    id: 'group/' + i, mode: 'port', personnel: 50, cargo: 10, arrived: true, equipped: true, returning: false,
    status: { stage: i === 543 ? 'staged' : 'deployed', destination: 'CD-NK', regionId: i === 543 ? null : 'CD-NK' },
  }))
  const incidents = Array.from({ length: 25 }, (_, i) => ({
    id: 'raid/sea #+' + i, on: '2000-01-01', country: 'France', region: 'Distant harbour', underway: i < 24, hits: 0,
    airRaid: { committed: 1, intercepted: 0, reached: 1 },
  }))
  let cursor
  await page.route('**/world-2000/security?*', async route => {
    const params = new URL(route.request().url()).searchParams
    if (params.get('territory') !== 'COD') return route.continue()
    if (params.get('view') === 'incidents') {
      cursor = params.get('before')
      return route.fulfill({ json: { strategicHistory: incidents.slice(24), hasOlderIncidents: false } })
    }
    if (params.get('view') !== 'military') return route.continue()
    const response = await route.fetch()
    await route.fulfill({ response, json: { ...await response.json(), overseas,
      strategicHistory: incidents.slice(0, 24), hasOlderIncidents: true } })
  })
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByLabel('Explore country').selectOption('COD')
  await chooseAdditionalSection(page, 'Military')
  const list = page.getByRole('region', { name: 'Overseas transport' })
  await expect(list.locator('section.notice')).toHaveCount(12)
  await list.getByRole('button', { name: 'Next', exact: true }).click()
  await expect(list).toContainText('2 / 46')
  await list.getByLabel('Transport stage').selectOption({ label: 'Staged offshore' })
  await expect(list.locator('section.notice')).toHaveCount(1)
  await expect(list.locator('section.notice')).toContainText('Staged offshore')
  await expect(list.locator('section.notice')).not.toContainText('Location')
  await expect(list.locator('section.notice')).toContainText('Destination')
  const history = page.getByRole('region', { name: 'Strategic incidents' })
  await expect(history.getByRole('listitem')).toHaveCount(24)
  await expect(history).not.toContainText('Distant harbour')
  await history.getByRole('button', { name: 'Older incidents' }).click()
  await expect(history).toContainText('Distant harbour')
  expect(cursor).toBe(incidents[23].id)
  await history.getByRole('button', { name: 'Latest incidents' }).click()
  await expect(history.getByRole('listitem')).toHaveCount(24)
})

test('scopes conflicts to the selection and restores filters after visiting a battle', async ({ page }) => {
  test.setTimeout(120_000)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByLabel('Explore country')
  const region = page.getByLabel('Explore region')
  await country.selectOption('CZE')
  await chooseAdditionalSection(page, 'Military')
  const register = page.getByRole('region', { name: 'Regional stationing and conflicts' })
  const conflicts = register.getByText('Conflicts', { exact: true })
  await conflicts.click()
  const scope = register.getByLabel('Conflict scope')
  const status = register.getByLabel('Conflict filter')
  await expect(scope).toHaveValue('country')
  await expect(register.getByText('No matching episodes.')).toBeVisible()
  await scope.selectOption('world')
  await status.selectOption('past')
  await expect(register.getByText('No matching episodes.')).toBeVisible()
  await status.selectOption('open')
  await register.getByText('Regional bases', { exact: true }).click()
  await register.getByLabel('Base category').selectOption('Land')
  await register.locator('summary').filter({ hasText: /^ETH · ERI/ }).click()
  const front = register.getByRole('button', { name: /Tigray/ })
  await front.click()
  const battle = page.getByRole('region', { name: 'Battle detail' })
  await battle.getByRole('button', { name: 'Ethiopia', exact: true }).click()
  await page.getByRole('button', { name: 'Return to battle' }).click()
  await battle.getByRole('button', { name: '← Military' }).click()
  await expect(country).toHaveValue('CZE')
  await expect(scope).toHaveValue('world')
  await expect(status).toHaveValue('open')
  await expect(register.getByLabel('Base category')).toHaveValue('Land')
  await expect(front).toBeFocused()

  await country.selectOption('RWA')
  await chooseAdditionalSection(page, 'Military')
  await conflicts.click()
  await expect(scope).toHaveValue('country')
  await expect(register.getByText(/Second Congo War/)).toHaveCount(1)
  await expect(register.getByText(/Ethiopian–Eritrean/)).toHaveCount(0)
  await region.selectOption('RW-01')
  await chooseAdditionalSection(page, 'Military')
  await conflicts.click()
  await expect(scope).toHaveValue('region')
  await expect(register.getByText('No matching episodes.')).toBeVisible()
  await scope.selectOption('country')
  await expect(register.getByText(/Second Congo War/)).toHaveCount(1)

  await country.selectOption('COD')
  await region.selectOption('CD-NK')
  await chooseAdditionalSection(page, 'Military')
  await conflicts.click()
  await expect(scope).toHaveValue('region')
  await expect(register.locator('[data-battle]')).toHaveCount(1)
  await expect(register.locator('[data-battle]')).toContainText('North Kivu')
  const episode = register.locator('summary').filter({ hasText: /^COD · UGA/ })
  await episode.click()
  await expect(register.locator('[data-battle]')).toHaveCount(0)
  await episode.click()
  await expect(register.locator('[data-battle]')).toHaveCount(1)
  await register.locator('[data-battle]').click()
  const theatre = battle.getByRole('table', { name: 'All fronts' })
  await expect(theatre.locator('tr[aria-current]')).toContainText('North Kivu')
  await battle.getByRole('button', { name: 'Fronts in combat · 0' }).click()
  await expect(battle.getByText('No matching fronts.')).toBeVisible()
  await battle.getByRole('button', { name: 'Open fronts · 2' }).click()
  await theatre.getByRole('button').click()
  await expect(region).toHaveValue('CD-EQ')
  await expect(theatre.getByRole('button', { name: 'North Kivu' })).toBeVisible()
  await battle.getByRole('button', { name: '← Military' }).click()
  await expect(region).toHaveValue('CD-NK')
  await expect(scope).toHaveValue('region')
  await expect(register.locator('[data-battle]')).toBeFocused()
})

test('limits agreements and refugee counts to their actual regions', async ({ request }) => {
  test.setTimeout(100_000)
  const world = '/api/v1/worlds/world-2000'
  const security = async (territory, date = '') => (await request.get(world + '/security?territory=' + territory + date)).json()
  const opening = '&date=2000-01-01'
  const us = await security('USA', opening)
  const california = await security('US-CA', opening)
  const rhine = await security('DE-NW', opening)
  expect(us.stationAgreements.length).toBeGreaterThan(0)
  expect(california.stationAgreements).toEqual([])
  expect(rhine.stationAgreements).toContainEqual(expect.objectContaining({ region: 'DE-NW', guest: 'USA' }))
  expect(rhine.stationAgreements.every(item => item.region === 'DE-NW')).toBe(true)
  expect(california.burden).toBeFalsy()

  await advanceUntil(request, world, '2000-03-01')
  const rwanda = await security('RWA')
  const regions = await Promise.all(['RW-01', 'RW-02', 'RW-03', 'RW-04', 'RW-05'].map(id => security(id)))
  for (const key of ['sheltered', 'fledAbroad']) {
    expect(regions.reduce((sum, item) => sum + item[key], 0)).toBe(rwanda[key])
  }
  expect(regions[0].coalitionInvolvement).toEqual([])
})

// These fixtures replace parts of a complete view. Ask for the full body even
// when the production client could reuse a projection or a cached response.
function fullView(route) {
  const url = new URL(route.request().url())
  url.searchParams.delete('since')
  url.searchParams.delete('fromView')
  return route.fetch({ url: url.href })
}

test('shows restricted legislative voting rules in Czech on a phone', async ({ request, page }) => {
  test.setTimeout(120_000)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-03-01')
  const response = await request.get('/api/v1/worlds/world-2000?layers=0&territory=SLE&panel=politics')
  const sle = (await response.json()).countries.find(c => c.id === 'SLE')
  expect(sle.institutions.constitution.mandate).toMatchObject({ years: 5, limit: 2, next: '2001-02-26' })
  await page.setViewportSize({ width: 320, height: 800 })
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  for (const [id, label] of [['JOR', 'Jediný nepřenosný hlas'], ['SLE', 'Metoda největších zbytků']]) {
    await page.getByLabel('Vybrat stát', { exact: true }).selectOption(id)
    await page.locator('.territory-navigation').getByRole('button', { name: 'Politika', exact: true }).click()
    const politics = page.getByRole('region', { name: 'Politický život' })
    const trigger = politics.getByText('Strany, mandáty a průzkumy', { exact: true })
    const chamber = politics.locator('details.assembly').filter({ hasText: 'Strany, mandáty a průzkumy' })
    await expect(trigger).toBeVisible()
    if (!await chamber.evaluate(node => node.open)) await trigger.click()
    await expect(chamber.getByText(label, { exact: false })).toBeVisible()
    if (id === 'SLE') await expect(chamber).toContainText('podíly hlasů se zaokrouhlují na celá procenta')
    await expect.poll(() => chamber.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1)
    await expectNoDataSources(chamber)
    await page.getByRole('button', { name: 'Zavřít podrobnosti' }).click()
  }
})

test('shows local council votes and their share of the electorate in the Czech timeline', async ({ request, page }) => {
  test.setTimeout(120_000)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-03-01')
  await page.setViewportSize({ width: 320, height: 800 })
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const order = snapshot.countries?.find(c => c.id === 'SOM')?.politics?.order
    if (order) {
      const current = { date: snapshot.date, level: order.level, form: order.form, authority: order.authority }
      order.history = [
        { ...current, reason: 'Regional councils withheld consent',
          councilVote: { regions: 3, approving: 2, eligible: 1000, represented: 340 } },
        { ...current, reason: 'Central administration restored', authority: 'Provisional government',
          councilVote: { regions: 3, approving: 2, eligible: 1000, represented: 660 } },
      ]
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('SOM')
  await page.locator('.territory-navigation').getByRole('button', { name: 'Politika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Politický život' })
  await panel.locator('summary').filter({ hasText: 'Vývoj ústavy a režimu' }).click()
  const votes = panel.locator('.council-vote')
  await expect(votes).toHaveCount(2)
  await expect(votes.first()).toContainText('Regiony pro dohodu 2/3')
  await expect(votes.first()).toContainText(/Podíl voličů zastoupených těmito radami 66\s*%/)
  await expect(votes.last()).toContainText(/34\s*%/)
  await expect.poll(() => votes.first().evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await panel.getByLabel('Jen změny státní formy, práv nebo držitele moci').check()
  await expect(votes).toHaveCount(1)
  await expect(votes.first()).toContainText(/66\s*%/)
})

test('explains the provisional government before regular elections resume', async ({ request, page }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=COG&layers=0')).json()
  const { order } = view.countries.find(c => c.id === 'COG').politics
  expect(order).toMatchObject({ suspended: true, settlement: 'Preparations for constitutional talks',
    transitionTerm: { review: '2001-01-01', flexible: true } })
  await useBasemapOnly(page)
  await page.goto('/')
  const countries = page.getByLabel('Explore country', { exact: true })
  await countries.selectOption('COG')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Political life' })
  await expect(panel.getByText(order.settlement, { exact: true })).toBeVisible()
  await expect(panel.getByText('Constitution and elections suspended', { exact: true })).toBeVisible()
  await expect(panel.getByText(/Transition timetable.*2001/)).toBeVisible()
  await expectNoDataSources(panel)
  await countries.selectOption('RWA')
  await expect(panel.getByText(/End of agreed interim term.*2003/)).toBeVisible()
  await expect(panel.getByText(/Transition timetable/)).toHaveCount(0)
  await countries.selectOption('CZE')
  await expect(panel.getByText(/End of agreed interim term/)).toHaveCount(0)
  await expect(panel.getByText(order.settlement)).toHaveCount(0)
})

test('regional ballot shows the district result and two separate government decisions', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const { date } = snapshot
    snapshot.constitution = {
      processes: [], states: [], federations: [],
      order: { zones: [], movements: [], governments: [], ballots: [
        { region: 'CZ-71', parent: 'CZE', recipient: 'POL', name: 'Olomouc', opened: date, changed: date,
          stage: 'Ratified', peaceSettlement: true, observers: ['IRL', 'AUT', 'CHE'], movement: 'REG-CZ-71',
          decisions: [{ country: 'CZE', approved: true, term: 1, votes: 106, seats: 200 },
            { country: 'POL', approved: true, term: 1, votes: 279, seats: 460 }],
          vote: { on: date, electorate: 500000, displaced: 5000, inaccessible: 1200, yes: 187500,
            no: 112500, invalid: 1000, cast: 301000 } },
      ] },
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await countries.selectOption('CZE')
  const panel = page.getByLabel('Statehood and borders')
  const vote = panel.locator('.territorial-ballot')
  await expect(vote).toContainText('Ratified')
  await expect(vote.getByText('62.5%', { exact: true })).toBeVisible()
  await expect(vote.getByText('Turnout', { exact: true }).locator('..')).toContainText('60.2%')
  await expect(vote).toContainText('106 / 200')
  await expect(vote).toContainText('279 / 460')
  await expect(vote).toContainText('Switzerland')
  await expectNoDataSources(vote)
  await panel.getByRole('button', { name: 'Map of territorial changes' }).click()
  await expect(page.locator('.map-footer .legend').filter({ hasText: 'Process suspended' })).toBeVisible()
  await countries.selectOption('POL')
  await expect(vote).toContainText('Olomouc')
  await page.setViewportSize({ width: 350, height: 750 })
  await expect.poll(() => vote.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
})

test('territory overview follows the current state name and individual recognition', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const government = snapshot.countries.find(c => c.id === 'SRB')
    government.name = 'Serbia and Montenegro'
    snapshot.constitution = {
      processes: [], states: [], federations: [],
      order: { zones: [], movements: [], governments: [
        { id: 'SRB', name: government.name, flag: 'rs-2000', status: 'Union', since: snapshot.date,
          unitedNations: true, recognition: ['GBR'], lost: false },
      ] },
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await expect(countries.locator('option[value="SRB"]')).toHaveText('Serbia and Montenegro')
  await countries.selectOption('SRB')
  const panel = page.locator('section[aria-label="Statehood and borders"]')
  await expect(panel).toContainText('United Nations')
  await panel.getByText('Recognition by governments', { exact: false }).click()
  await expect(panel.getByText('United Kingdom', { exact: true })).toBeVisible()
  await expectNoDataSources(panel)
})

test('opens regional aggregate food accounts in the main game', async ({ page }) => {
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=CZE/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const region = snapshot.countries.find(item => item.id === 'CZE').regions.find(item => item.id === 'CZ-10')
    const routes = ['NS', 'NB', 'ON', 'QC', 'PE', 'MB', 'SK'].map((code, i) => ({
      from:{ id:'CA-' + code, name:code, latitude:45, longitude:-64 },
      to:{ id:region.id, name:region.name, latitude:region.latitude, longitude:region.longitude },
      capacity:5, delivered:i === 0 ? 2 : 1,
      shipping:{ fromPort:'Halifax', toPort:'Hamburg', accessKm:0, transferKm:650, emergencyImport:i === 0 },
    }))
    snapshot.foodMarket = { unitPriceUsd:0.2, routes }
    region.localFood = { restrictedReport: 4, demand: 10, consumed: 6, closingStock: 1, harvest: 7, unitPrice: 1, imports: 0,
      exports: 0, aidReceived: 0, aidSent: 0 }
    await route.fulfill({ response, json: snapshot })
  })
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=SK-BL/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const region = snapshot.countries.find(item => item.id === 'SVK').regions.find(item => item.id === 'SK-BL')
    region.accounts = { ...region.accounts, food: {
      nutrition: { reportedStage: 3, months: 0, directDeaths: 0, diseaseDeaths: 2,
        totalDirectDeaths: 10, totalDiseaseDeaths: 4, aidRequested: true },
      harvest: 8.5644, demand: 1, consumed: 1, imports: 0, exports: 0, closingStock: 7.5644, unitPrice: 1,
      aidReceived: 0, aidSent: 0, causeId: null,
    } }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Food')
  const national = page.getByRole('region', { name: 'Food market' })
  await expect(national.getByRole('term').filter({ hasText:/^Food stock$/ })).toBeVisible()
  await expect(national.getByText('Food emergency')).toBeVisible()
  await expect(national.getByText('Emergency imports dispatched')).toContainText('2 food units · 0.4m USD')
  await national.getByText('External trade routes', { exact:true }).click()
  const arrivals = national.getByRole('region', { name:'External trade routes' })
  await arrivals.getByLabel('Route status').selectOption('emergency')
  await expect(arrivals.getByRole('listitem')).toHaveCount(1)
  await expect(arrivals.getByRole('listitem')).toContainText('Emergency purchase')
  await expect(arrivals.getByRole('listitem')).toContainText('Halifax')
  const desktop = page.viewportSize()
  await page.setViewportSize({ width:320, height:568 })
  await arrivals.getByRole('button', { name:/Filters/ }).click()
  const status = arrivals.getByLabel('Route status')
  await expect(status).toHaveValue('emergency')
  await status.evaluate(el => el.scrollIntoView({ block:'center' }))
  await expect(page.getByRole('button', { name:'Back to top' })).toBeVisible()
  for (const select of [status, page.getByLabel('Jump to section', { exact:true })]) {
    // Native controls do not expose clipped option text via scrollWidth.
    await expect.poll(() => select.evaluate(el => {
      const style = getComputedStyle(el)
      const context = document.createElement('canvas').getContext('2d')
      context.font = [style.fontWeight,style.fontSize,style.fontFamily].join(' ')
      return el.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight)
        - context.measureText(el.selectedOptions[0].text).width
    })).toBeGreaterThanOrEqual(20) // dropdown arrow
  }
  await page.setViewportSize(desktop)
  await expect(national.getByText('Regional food shortages')).toBeVisible()
  await expect(national.locator('dl div').filter({ hasText: 'Unavailable locally' }).first()).toContainText('3 food units')
  await expect(national.locator('dl div').filter({ hasText: 'Unaffordable food' }).first()).toContainText('1 food unit')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('SVK')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('SK-BL')
  const navigation = page.getByRole('group', { name: 'Territory view' })
  await navigation.getByLabel('More sections').click()
  await navigation.getByRole('button', { name: 'Food', exact: true }).click()
  const food = page.getByRole('region', { name: 'Food market' })
  // Signed-in observers also have a credit button inside the production value.
  const production = food.locator('dl div').filter({ hasText: 'Food production' }).locator('dd')
  await expect(production).toBeVisible()
  await expect(food.getByText('Food security · Food crisis')).toBeVisible()
  await expect(food.getByText('Emergency food aid requested')).toBeVisible()
  await expect(food.locator('dl div').filter({ hasText: 'Cumulative deaths from hunger and disease' }).locator('dd')).toHaveText('14')
  await expect(production).toHaveText(/^8\.56 food units\b/)
  await expect(food.locator('dl div').filter({ hasText: 'Closing stock' }).locator('dd')).toHaveText('7.56 food units')
  await page.unrouteAll({ behavior: 'wait' })
})

test('coalition entries fold into one dispatch and remain searchable by country', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const reports = ['CAN', 'CZE', 'AUS'].flatMap(countryId => {
      const talk = { id: 'talk/' + countryId, type: 'negotiation', date: snapshot.date, countryId: 'FJI',
        partnerCountryId: countryId, title: 'Coalition agreement reached', explanation: 'Agreement' }
      return [talk, { ...talk, id: talk.id + '/entry', type: 'war_entry', title: 'Joined an ongoing war',
        countryId, partnerCountryId: 'SVK', causeId: talk.id }]
    })
    snapshot.events = [{ ...reports[1], title: 'Coalition negotiations and entries', reports }]
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('button', { name: 'Events', exact: true }).click()
  const panel = page.getByRole('region', { name: 'World dispatches' })
  await expect(panel.locator('.dispatch-list button')).toHaveCount(0)
  await expect(panel.locator('summary')).toContainText('Countries joining · 3')
  await panel.locator('summary').click()
  await expect(panel.locator('li')).toHaveCount(3)
  await panel.getByRole('searchbox').fill('Czechia')
  await expect(panel.getByRole('button', { name: /Joined an ongoing war/ })).toHaveCount(1)
})

test('combines dispatch search, country, region and type across the available news', async ({ page }) => {
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const entry = (id, type, countryId, regionId, title, explanation = '') => ({
      id, type, date: snapshot.date, countryId, regionId, title, explanation, causeId: null,
    })
    snapshot.events = [
      entry('cross-border-a', 'historical_migration', 'CZE', 'CZ-10', 'First arrivals'),
      entry('cross-border-b', 'estimated_migration', 'CZE', 'CZ-10', 'Further arrivals'),
      ...Array.from({ length: 10 }, (_, index) => entry('energy-' + index, 'regional_energy_shortage', 'CZE', 'CZ-10', `Energy dispatch ${index}`)),
      entry('sk-capital', 'harvest_shortfall', 'SVK', 'SK-BL', 'Lower harvest', 'Dry conditions reduced output.'),
      entry('sk-east', 'harvest_shortfall', 'SVK', 'SK-KI', 'Eastern harvest falls'),
      entry('sk-capital-energy', 'regional_energy_shortage', 'SVK', 'SK-BL', 'Power shortage'),
    ]
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('button', { name: 'Events', exact: true }).click()
  const panel = page.getByRole('region', { name: 'World dispatches' })
  await expect(panel.getByRole('status')).toHaveText('15 of 15')
  const eventType = panel.getByRole('combobox', { name: 'Event type' })
  await expect(eventType).not.toContainText(/estimat/i)
  await eventType.selectOption({ label: 'Cross-border migration' })
  await expect(panel.getByRole('status')).toHaveText('2 of 15')
  await panel.getByRole('button', { name: 'Clear filters' }).click()
  const country = panel.getByRole('combobox', { name: 'Country', exact: true })
  const region = panel.getByRole('combobox', { name: 'Region', exact: true })
  await country.selectOption('SVK')
  await expect(panel.getByRole('status')).toHaveText('3 of 15')
  await region.selectOption('SK-BL')
  await expect(panel.getByRole('status')).toHaveText('2 of 15')
  await panel.getByRole('combobox', { name: 'Event type' }).selectOption('harvest_shortfall')
  await expect(panel.getByRole('status')).toHaveText('1 of 15')
  await panel.getByRole('searchbox', { name: 'Search dispatches' }).fill('dry Bratislava')
  await expect(panel.getByRole('button', { name: /Lower harvest/ })).toBeVisible()
  await panel.getByRole('searchbox', { name: 'Search dispatches' }).fill('unmatched')
  await expect(panel.getByText('No dispatches match these filters.')).toBeVisible()
  await panel.getByRole('searchbox', { name: 'Search dispatches' }).fill('')
  const detail = page.waitForRequest(request => new URL(request.url()).searchParams.get('territory') === 'SK-BL')
  await panel.getByRole('button', { name: /Lower harvest/ }).click()
  await detail
  await expect(page.getByRole('heading', { name: 'Lower harvest' })).toBeVisible()
  await country.selectOption('CZE')
  await expect(region).toHaveValue('')
  await expect(panel.getByRole('status')).toHaveText('0 of 15')
  await panel.getByRole('button', { name: 'Clear filters' }).click()
  await expect(panel.getByRole('status')).toHaveText('15 of 15')
  await panel.getByRole('button', { name: 'Close dispatches' }).click()
  await expect(panel).toBeHidden()
  await expect(page.getByRole('button', { name: 'Events', exact: true })).toBeFocused()
  await page.unrouteAll({ behavior: 'wait' })
})

test('opens historical profiles and dated flags from the local atlas', async ({ page, request }) => {
  test.setTimeout(90_000)
  const profile = async id => (await request.get('/api/v1/worlds/world-2000/profile?territory=' + id + '&date=2000-01-01')).json()
  const liveDiplomacy = await (await request.get('/api/v1/worlds/world-2000/security?territory=COD')).json()
  expect(liveDiplomacy.ceasefires).toContainEqual(expect.objectContaining({
    id: 'second-congo-war', canPropose: true,
    scopes: expect.arrayContaining([expect.objectContaining({ id: 'CD-NK' }), expect.objectContaining({ id: 'CD-EQ' })]),
  }))
  const czechia = await profile('CZE')
  expect(czechia.currency.id).toBe('CZK')
  expect(czechia.organizations.some(organization => organization.id === 'NATO' && organization.memberCount === 19)).toBe(true)
  expect(czechia.organizations.some(organization => organization.id === 'EU')).toBe(false)
  const france = await profile('FRA')
  expect(france.currency).toMatchObject({ id: 'EUR', cash: ['FRF'] })
  expect(france.currency.members).toHaveLength(11)
  const monaco = (await profile('MCO')).currency
  expect(monaco).toMatchObject({
    id: 'SIM-MCO', cash: ['FRF'], authority: france.currency.authority, policyRate: france.currency.policyRate,
  })
  expect(monaco.unitsPerDollar).toBeCloseTo(france.currency.unitsPerDollar * 6.55957, 8)
  expect((await profile('KOS')).identity.flagStatus).toBe('Administration flag')
  expect((await profile('TLS')).currency.id).toBe('SIM-TLS')

  const mapLoaded = page.waitForResponse(mapResponse('country-labels.geojson'), { timeout: 20_000 })
  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await countries.selectOption('RWA')
  await expect(page.getByRole('heading', { name: 'Rwanda', exact: true })).toBeVisible()
  const countryFlag = page.locator('.territory-title .flag use')
  await expect(countryFlag).toHaveAttribute('href', /#flag-rw-2000$/)
  await expect.poll(() => countryFlag.evaluate(use => use.getBBox().width)).toBeGreaterThan(0)
  await chooseAdditionalSection(page, 'Profile')
  const report = page.getByRole('region', { name: 'Territory profile' })
  await expect(report.getByRole('heading', { name: 'Terrain and access' })).toBeVisible()
  await expect(report.getByText('Rwandan Franc', { exact: false })).toHaveCount(0)
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Currency and monetary policy' }).getByText('Rwandan Franc')).toBeVisible()
  await mapLoaded
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await expect(page.getByRole('checkbox', { name: 'Territory flags', exact: true })).toHaveCount(0)

  for (const [id, flag] of [['VAT', 'va-2000'], ['LCA', 'lc-2000']]) {
    await countries.selectOption(id)
    await expect(countryFlag).toHaveAttribute('href', new RegExp(`#flag-${flag}$`))
    await expect.poll(() => countryFlag.evaluate(use => use.getBBox().width)).toBeGreaterThan(0)
  }

  await countries.selectOption('CAN')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('CA-NU')
  await expect(page.getByRole('heading', { name: 'Nunavut', exact: true })).toBeVisible()
  await expect(page.locator('.territory-title .flag use')).toHaveAttribute('href', /^\/flags\/territorial\/ca-nu\.svg\?v=.*#flag-ca-nu$/)
  expect((await profile('CA-NU')).identity.flagStatus).toBe('Verified regional flag')
  expect((await profile('AUS-1932')).identity.flagStatus).toBe('No separate official flag')
  expect((await profile('NFK')).identity.flagStatus).toBe('Verified regional flag')
  expect((await profile('US-AK')).identity.flagStatus).toBe('Verified regional flag')
  expect((await profile('US-GA')).identity.flagStatus).toBe('Verified regional flag')
  expect((await profile('US-MS')).identity.flagStatus).toBe('Documented flag in use')
  await countries.selectOption('USA')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('US-MN')
  await expect(page.locator('.territory-title .flag use')).toHaveAttribute('href', /^\/flags\/territorial\/us-mn\.svg\?v=.*#flag-us-mn$/)
  expect((await profile('GRL')).identity.flagStatus).toBe('Documented regional design')
  expect((await profile('MNG')).identity.flagStatus).toBe('Documented national design')
  expect((await profile('LCA')).identity.flagStatus).toBe('Dated variant')
  const flagSprite = await (await request.get('/flags/catalog.svg')).text()
  expect(flagSprite).toMatch(/<symbol id="flag-mn"[^>]*><g fill="#ffd900">/)
  expect((await profile('PGA')).identity).toMatchObject({
    status: 'Disputed territory', administration: 'Philippine administration (Kalayaan, Palawan)',
  })
  expect((await profile('PGA')).currency.id).toBe('PHP')
  expect((await profile('BRN')).currency).toMatchObject({
    authority: 'Brunei Currency Board', historicalRegime: 'Currency board',
  })
  expect((await profile('CZE')).currency).toMatchObject({
    authority: 'Czech National Bank', historicalRegime: 'Managed float',
  })
  expect((await profile('CZE')).organizations).toContainEqual(
    expect.objectContaining({ id: 'IMF', memberCount: 182, memberSince: '1993-01-01' }),
  )
  expect(czechia.organizations).toEqual(expect.arrayContaining([
    expect.objectContaining({ id: 'UN', memberCount: 188, memberSince: '1993-01-19' }),
    expect.objectContaining({ id: 'WTO', memberCount: 135, memberSince: '1995-01-01' }),
    expect.objectContaining({ id: 'OECD', memberCount: 29, memberSince: '1995-12-21' }),
  ]))
  const yugoslavia = (await profile('SRB')).organizations
  expect(yugoslavia.map(organization => organization.id)).not.toContain('IMF')
  expect(yugoslavia).toEqual(expect.arrayContaining([
    expect.objectContaining({ id: 'UN', memberSince: null, participationStatus: 'General Assembly participation barred' }),
    expect.objectContaining({ id: 'OSCE', memberCount: 54, participationStatusSince: '1992-07-08' }),
  ]))
  expect((await profile('SVK')).organizations.map(organization => organization.id)).not.toContain('OECD')
  expect((await profile('QAT')).organizations).toContainEqual(expect.objectContaining({ id: 'OPEC', memberCount: 11 }))
  const cuba = (await profile('CUB')).organizations.find(organization => organization.id === 'OAS')
  expect(cuba).toMatchObject({ memberCount: 35, memberSince: '1952-07-16', participationStatusSince: '1962-01-31' })

  await countries.selectOption('CUB')
  await expect(page.locator('.map-layer-options')).toBeHidden()
  await chooseAdditionalSection(page, 'Diplomacy')
  const international = page.getByRole('region', { name: 'International status' })
  const oas = international.getByRole('row').filter({ hasText: 'Organization of American States' })
  await expect(oas.getByRole('cell')).toHaveText(['Government excluded from participation', '1962-01-31'])
  await oas.getByRole('button').click()
  await expect(international.getByText('Member since 1952-07-16')).toBeVisible()
})

test('shows opening civil administration at the scope of each territory', async ({ page, request }) => {
  const territoryIds = ['KOS', 'TLS', 'TL-BO', 'PSX', 'PS-WBK', 'PS-GZZ', 'SAH', 'MA-15', 'SDS', 'SS-EC', 'SD-KH', 'CZE']
  const entries = await Promise.all(territoryIds.map(async id => {
    const response = await request.get('/api/v1/worlds/world-2000/profile', { params: { territory: id, date: '2000-01-01' } })
    expect(response.ok(), id).toBeTruthy()
    return [id, (await response.json()).openingAdministration]
  }))
  const profiles = Object.fromEntries(entries)
  const caseIds = id => profiles[id].cases.map(item => item.id)
  expect(profiles.KOS).toMatchObject({ opening: '2000-01-01', cases: [{ id: 'kosovo', evidence: [
    { on: '1999-06-10', title: 'Civil and legal authority' },
    { on: '1999-06-10', title: 'Interim legal framework' },
    { on: '1999-12-15', title: 'Joint administration agreed' },
  ] }] })
  expect(profiles['TL-BO']).toEqual(profiles.TLS)
  expect(profiles.TLS.cases[0].evidence).toEqual(expect.arrayContaining([
    expect.objectContaining({ title: 'Transitional Administrator arrives', on: '1999-11-16', locator: 'paragraph 4, page 2' }),
    expect.objectContaining({ title: 'Judicial training in December 1999', on: null, locator: 'paragraph 44, page 10' }),
  ]))
  expect(caseIds('PSX')).toEqual(['palestinian-interim', 'west-bank', 'gaza'])
  expect(caseIds('PS-WBK')).toEqual(['palestinian-interim', 'west-bank'])
  expect(caseIds('PS-GZZ')).toEqual(['palestinian-interim', 'gaza'])
  expect(profiles.SAH).toEqual(profiles['MA-15'])
  expect(profiles.SDS).toEqual(profiles['SS-EC'])
  expect(profiles['SD-KH']).toBeNull()
  expect(profiles.CZE).toBeNull()

  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await countries.selectOption('PSX')
  await chooseAdditionalSection(page, 'Profile')
  const authority = page.getByRole('region', { name: 'Opening civil administration' })
  await expect(authority.getByRole('heading', { name: 'Civil administration on 2000-01-01' })).toBeVisible()
  await expect(authority.getByRole('heading', { name: 'West Bank areas A, B and C' })).toBeVisible()
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('PS-GZZ')
  await chooseAdditionalSection(page, 'Profile')
  await expect(authority.getByRole('heading', { name: 'Gaza Strip civil jurisdiction' })).toBeVisible()
  await expect(authority.getByRole('heading', { name: 'West Bank areas A, B and C' })).toHaveCount(0)
  await expect(authority.getByText(/the atlas shows|in the game/i)).toHaveCount(0)
  await expect(authority.getByText('Palestinian Council jurisdiction')).toBeVisible()
  await expectNoDataSources(authority)
  await countries.selectOption('TLS')
  await chooseAdditionalSection(page, 'Profile')
  await expect(authority.getByText('Transitional Administrator arrives')).toBeVisible()
  await expect(authority.getByText('Judicial training in December 1999')).toBeVisible()
  await expectNoDataSources(authority)
})

test('distinguishes historical monetary authority, currency and banknote issuance', async ({ page, request }) => {
  test.setTimeout(60_000)
  const profile = async id => {
    const response = await request.get('/api/v1/worlds/world-2000/profile?territory=' + id + '&date=2000-01-01')
    expect(response.ok()).toBeTruthy()
    return (await response.json()).currency
  }
  expect(await profile('SGP')).toMatchObject({
    authority: 'Monetary Authority of Singapore',
    historicalAuthority: null,
    openingCashIssuer: 'Board of Commissioners of Currency, Singapore',
  })
  expect(await profile('KOS')).toMatchObject({
    id: 'SIM-KOS',
    historicalAuthority: 'Banking and Payments Authority of Kosovo',
    openingCashIssuer: 'Deutsche Bundesbank',
    cash: ['DEM'],
  })
  for (const [id, cash, issuer] of [
    ['MCO', 'FRF', 'Bank of France'],
    ['SMR', 'ITL', 'Bank of Italy'],
    ['VAT', 'ITL', 'Bank of Italy'],
  ]) {
    expect(await profile(id)).toMatchObject({
      id: 'SIM-' + id,
      historicalCode: 'EUR',
      historicalAuthority: 'European Central Bank · Eurosystem',
      openingCashIssuer: issuer,
      cash: [cash],
    })
  }
  expect(await profile('PLW')).toMatchObject({
    id: 'USD', historicalAuthority: 'No separate monetary authority', openingCashIssuer: 'Federal Reserve',
  })
  expect(await profile('LBR')).toMatchObject({ authority: 'Central Bank of Liberia' })
  expect(await profile('PHL')).toMatchObject({ authority: 'Bangko Sentral ng Pilipinas' })

  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('SGP')
  await chooseAdditionalSection(page, 'Economy')
  const report = page.getByRole('region', { name: 'Currency and monetary policy' })
  await expect(report.getByText('Monetary Authority of Singapore', { exact: true })).toBeVisible()
  await expect(report.getByText('Board of Commissioners of Currency, Singapore', { exact: true })).toBeVisible()
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('MCO')
  await chooseAdditionalSection(page, 'Economy')
  await expect(report.getByText('Opening monetary unit', { exact: true })).toBeVisible()
  await expect(report.getByText(/the simulation uses/i)).toHaveCount(0)
  await expect(report.getByText('Euro', { exact: true })).toBeVisible()
  await expect(report.getByText('FRF', { exact: true })).toBeVisible()

  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const opening = await (await request.get('/api/v1/worlds/world-2000?date=2000-01-01')).json()
  const number = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
  for (const id of ['CZE', 'USA']) {
    const country = opening.countries.find(item => item.id === id)
    const openingCurrency = await profile(id)
    expect(country.unitsPerDollar).toBe(openingCurrency.unitsPerDollar)
    await page.getByRole('combobox', { name: 'Explore country' }).selectOption(id)
    await chooseAdditionalSection(page, 'Economy')
    await page.getByLabel('Detailed amounts and USD equivalents').check()
    const output = page.getByLabel('National economic output').getByRole('definition')
    const equivalent = country.currency === 'USD' ? '' : ' (' + number.format(country.nominalOutput / openingCurrency.unitsPerDollar) + 'm USD)'
    await expect(output).toHaveText(number.format(country.nominalOutput) + 'm ' + country.currency + equivalent)
  }
})

test('reconciles all national totals with their regions in live and archived views', async ({ request }) => {
  const atlasResponse = await request.get('/maps/atlas.json')
  expect(atlasResponse.ok()).toBeTruthy()
  const atlas = await atlasResponse.json()
  const directory = new Map(atlas.countries.map(country => [country.id, country]))
  const sum = (regions, key) => regions.reduce((total, region) => total + region[key], 0)
  const consistent = (received, expected) =>
    expect(Math.abs(received - expected)).toBeLessThanOrEqual(Math.max(1e-7, Math.abs(expected) * 1e-10))

  for (const date of ['', '&date=2000-01-01']) {
    const response = await request.get('/api/v1/worlds/world-2000?regionalMetrics=true' + date)
    expect(response.ok()).toBeTruthy()
    const world = await response.json()
    expect(world.countries).toHaveLength(198)
    expect(world.countries.flatMap(country => country.regions)).toHaveLength(3470)
    for (const country of world.countries) {
      const { regions } = country
      expect(country.population).toBe(sum(regions, 'population'))
      expect(country.presentPopulation).toBe(sum(regions, 'presentPopulation'))
      for (const key of ['areaKm2', 'nominalOutput', 'realOutput', 'foodStock']) {
        consistent(country[key], sum(regions, key))
      }
      for (const key of ['gdpPerCapita', 'purchasingPower', 'satisfaction']) {
        consistent(country[key], regions.reduce((total, region) => total + region[key] * region.presentPopulation, 0) / country.presentPopulation)
      }
      for (const key of ['stock', 'imports', 'exports']) {
        consistent(country.energy[key], sum(regions, 'energy' + key[0].toUpperCase() + key.slice(1)))
      }
      expect(directory.get(country.id).population).toBe(country.population)
      if (date) {
        consistent(directory.get(country.id).gdpPerCapita, country.gdpPerCapita)
        consistent(directory.get(country.id).areaKm2, country.areaKm2)
      }
    }

    const denmark = world.countries.find(country => country.id === 'DNK')
    expect(denmark.regions.map(region => region.id)).toEqual(expect.arrayContaining(['GRL', 'FRO']))
    expect(world.countries.some(country => country.id === 'GRL')).toBe(false)
  }
})

test('loads physical tiles on demand and shows opening CTBT status', async ({ page, request }) => {
  test.setTimeout(60_000)
  const profile = async id => (await request.get('/api/v1/worlds/world-2000/profile?territory=' + id + '&date=2000-01-01')).json()
  expect((await profile('CZE')).nuclearPolicy.simulatedChanges).toEqual({})
  expect((await profile('CZE')).nuclearPolicy.ctbtStatus).toBe('Ratified')
  expect((await profile('RUS')).nuclearPolicy.ctbtStatus).toBe('Signed')
  expect((await profile('IND')).nuclearPolicy.ctbtStatus).toBe('No deposit recorded')
  expect((await profile('BRA')).nuclearPolicy.regionalTreaties).toEqual([
    { id: 'TLATELOLCO', name: 'Treaty of Tlatelolco', status: 'In force' },
  ])
  expect((await profile('PHL')).nuclearPolicy.regionalTreaties).toEqual([
    { id: 'BANGKOK', name: 'Treaty of Bangkok', status: 'Signed' },
  ])
  expect((await profile('CZ-10')).terrain).toMatchObject({
    climate: { Continental: 1 },
    landCover: { Forest: expect.any(Number), 'Built-up land': expect.any(Number) },
  })

  await page.goto('/')
  await expect(page.getByRole('combobox', { name: 'Explore country' })).toBeVisible()
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  const physical = page.getByRole('combobox', { name: 'Physical layer' })
  const landscape = page.waitForResponse(mapResponse('landscape-labels.geojson'), { timeout: 30_000 })
  for (const [layer, label] of [['climate', 'Climate zones'], ['land-cover', 'Land cover']]) {
    const tile = page.waitForResponse(response => response.ok() &&
      new URL(response.url()).pathname.startsWith('/maps/physical/' + layer + '/'), { timeout: 30_000 })
    await physical.selectOption(layer)
    expect((await tile).headers()['content-type']).toContain('image/png')
    await expect(page.locator('.legend[aria-label="' + label + '"]')).toBeVisible()
  }
  const labels = (await (await landscape).json()).features.map(item => item.properties.name)
  expect(labels).toEqual(expect.arrayContaining(['Sahara', 'Nile', 'Himalayas', 'Elbe · Labe', 'Krkonoše', 'Tibetan Plateau', 'Black Sea']))
  await page.getByRole('checkbox', { name: 'Political names' }).uncheck()
  await expect(page.getByRole('checkbox', { name: 'Political names' })).not.toBeChecked()
  await page.getByRole('button', { name: 'Political', exact: true }).click()
  await expect(physical).toHaveValue('')
})

test('atlas display points stay within their territory, including islands and concave regions', async () => {
  const read = async file => JSON.parse(await readFile(new URL('../public/maps/' + file, import.meta.url), 'utf8'))
  const { countries } = await read('atlas.json')
  const corrections = territoryAnchors()
  expect(Object.keys(corrections)).toEqual(expect.arrayContaining(['IN-AN', 'IN-LD', 'IN-AP', 'IN-JK', 'NZL']))
  for (const [file, entries] of [['countries', countries], ['regions', countries.flatMap(country => country.regions)]]) {
    const boundaries = new Map((await read(file + '.geojson')).features.map(f => [f.properties.id, f.geometry]))
    const outside = entries.filter(({ id, longitude, latitude }) => {
      const position = corrections[id]?.slice(2) ?? [longitude, latitude]
      return !containsPoint(boundaries.get(id), position)
    })
    expect(outside.map(entry => entry.id)).toEqual([])
  }
})

test('all settlement anchors are inside their assigned region and country', async () => {
  const load = async name => JSON.parse(await readFile(new URL('../public/maps/' + name + '.geojson', import.meta.url), 'utf8')).features
  const byId = async name => new Map((await load(name)).map(feature => [feature.properties.id, feature]))
  const regions = await byId('regions')
  const countries = await byId('countries')
  const places = await load('places')
  expect(new Set(places.map(place => place.properties.id))).toEqual(new Set(regions.keys()))
  const keys = new Set(places.map(({ properties }) => properties.id + '|' + properties.name))
  for (const city of ['CZ-20|Kladno', 'CZ-64|Brno', 'IN-MH|Mumbai', 'IN-MH|Navi Mumbai', 'US-NY|New York', 'LB-BA|Beirut'])
    expect(keys.has(city), city).toBe(true)
  const misplaced = places.filter(place => {
    const region = regions.get(place.properties.id)
    const country = countries.get(region?.properties.countryId)
    return !country || !containsPoint(region.geometry, place.geometry.coordinates) ||
      !containsPoint(country.geometry, place.geometry.coordinates)
  })
  expect(misplaced.map(place => place.properties.name)).toEqual([])
})

test('finds settlements by alternate name and opens the right region after changing maps', async ({ page, request }) => {
  test.setTimeout(100_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'en', tourDone: true, reduced: true })))
  await page.goto('/')
  const search = page.locator('dialog.desk[open]')
  async function find(query, city, region) {
    await page.keyboard.press('Control+k')
    await search.getByRole('searchbox').fill(query)
    const result = search.locator('.desk-row').filter({ hasText: 'City · ' + region })
      .filter({ has: page.getByText(city, { exact: true }) })
    await expect(result.locator('strong')).toHaveText(city)
    await result.click()
    await expect(search).not.toBeVisible()
    const bounds = await page.getByLabel('Interactive political map').boundingBox()
    await expect.poll(async () => {
      await page.mouse.click(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2)
      return page.locator('.territory-title h2').textContent({ timeout: 1000 }).catch(() => '')
    }, { timeout: 15_000 }).toBe(region)
    const list = page.locator('.region-settlements')
    await expandSection(list)
    await list.getByRole('button', { name: city, exact: true }).click()
    await expect(list).not.toBeVisible()
  }
  await page.locator('.country-picker option[value="CZE"]').waitFor({ state: 'attached' })
  await find('Pilsen', 'Plzeň', 'Plzeň')
  await find('Taipei', 'Taipei', 'Taiwan')
  const offer = await request.get('/api/v1/worlds/world-2000/states/offer?region=CZ-64')
  expect(offer.ok()).toBe(true)
  expect((await offer.json()).cities).toContain('Brno')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.locator('.country-picker option[value="ARV"]').waitFor({ state: 'attached' })
  await find('highmere', 'Highmere', 'Highlands')
})

test('switches map layouts with the language and preserves short and multiline Czech names', async ({ page }) => {
  await useBasemapOnly(page)
  const initial = page.waitForResponse(mapResponse('country-labels.geojson'))
  await page.goto('/')
  await initial
  await page.getByRole('button', { name: 'Preferences', exact: true }).click()
  const countryLabels = page.waitForResponse(mapResponse('country-labels.cs.geojson'))
  await page.getByRole('dialog').getByLabel('Language').selectOption('cs')
  const countries = (await (await countryLabels).json()).features
  expect(countries).toHaveLength(198)
  const label = id => countries.find(item => item.properties.id === id).properties
  expect(label('COD').text).toBe('DR Kongo')
  expect(label('COG').text).toBe('Kongo')
  expect(label('CAF').text).toBe('Středoafrická\nrepublika')
  await page.keyboard.press('Escape')
  const regionalLabels = page.waitForResponse(mapResponse('region-labels.cs.geojson'))
  await page.getByLabel('Úroveň území').selectOption('region')
  const regions = (await (await regionalLabels).json()).features
  expect(regions).toHaveLength(3470)
  expect(regions.find(item => item.properties.id === 'CZ-10').properties.text).toBe('Praha')
  expect(regions.find(item => item.properties.id === 'CZ-51').properties.text.replaceAll('\n', ' ')).toBe('Liberecký kraj')
  expect(regions.find(item => item.properties.id === 'DE-BY').properties.text).toBe('Bavorsko')
})

test('opens a settlement’s region and loads detailed lakes at regional zoom', async ({ page, request }) => {
  test.setTimeout(60_000)
  await useBasemapOnly(page)
  const mapLoaded = page.waitForResponse(mapResponse('country-labels.geojson'))
  await page.goto('/')
  await mapLoaded
  await page.getByLabel('Territory level').selectOption('country')
  const menu = page.locator('summary').filter({ hasText: 'Map layers' })
  await menu.click()
  const placesLoaded = page.waitForResponse(mapResponse('places.geojson'))
  await page.getByRole('checkbox', { name: 'Settlements' }).check()
  const { features } = await (await placesLoaded).json()
  const prague = features.find(item => item.properties.name === 'Prague')
  expect(prague.properties).toMatchObject({ id: 'CZ-10', territory: 'Prague' })
  expect(features.find(item => item.properties.name === 'Sevastopol')?.properties.id).toBe('UA-40')
  await page.getByRole('checkbox', { name: 'Political names' }).uncheck()

  const { sites } = await (await request.get('/api/v1/worlds/world-2000/infrastructure')).json()
  const airport = sites.find(site => site.id === 'airport-prague-ruzyne')
  const infrastructure = page.getByRole('checkbox', { name: 'Infrastructure', exact: true })
  await infrastructure.check()
  const lakesLoaded = page.waitForResponse(mapResponse('regional-lakes.geojson'), { timeout: 30_000 })
  await page.getByRole('combobox', { name: 'Find infrastructure' }).selectOption(airport.id)
  const lakes = await (await lakesLoaded).json()
  expect(lakes.features.length).toBeGreaterThan(1000)
  await infrastructure.uncheck()
  await page.getByRole('button', { name: 'Close details' }).click()
  await menu.click()

  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const [longitude, latitude] = prague.geometry.coordinates
  const scale = 512 * 2 ** 8
  const point = {
    x: bounds.x + bounds.width / 2 + (longitude - airport.longitude) / 360 * scale,
    y: bounds.y + bounds.height / 2 + (mercatorY(latitude) - mercatorY(airport.latitude)) * scale,
  }
  await expect.poll(async () => {
    await page.mouse.click(point.x, point.y)
    return page.getByRole('heading', { name: 'Prague', exact: true }).isVisible()
  }, { timeout: 15_000 }).toBe(true)
})

test('opens Crimea and Sevastopol under Ukrainian administration', async ({ page, request }) => {
  const [countries, regions] = await Promise.all(['countries', 'regions'].map(async name =>
    (await (await request.get('/maps/' + name + '.geojson')).json()).features))
  const ukraine = countries.find(feature => feature.properties.id === 'UKR')
  const russia = countries.find(feature => feature.properties.id === 'RUS')
  const openingRegions = [
    ['UA-43', 'Autonomous Republic of Crimea', 'Autonomous republic', [34.1, 45.3]],
    ['UA-40', 'Sevastopol', 'City with special status', [33.53, 44.6]],
  ]
  for (const [id, name, status, point] of openingRegions) {
    const region = regions.find(feature => feature.properties.id === id)
    expect(region.properties).toMatchObject({ countryId: 'UKR', name })
    expect(containsPoint(region.geometry, point)).toBe(true)
    expect(containsPoint(ukraine.geometry, point)).toBe(true)
    expect(containsPoint(russia.geometry, point)).toBe(false)
    const profile = await (await request.get('/api/v1/worlds/world-2000/profile?territory=' + id + '&date=2000-01-01')).json()
    expect(profile.identity.status).toBe(status)
    expect(profile.currency.id).toBe('UAH')
  }
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('UKR')
  for (const [id, name] of openingRegions) {
    await page.getByRole('combobox', { name: 'Explore region' }).selectOption(id)
    await expect(page.getByRole('heading', { name, exact: true })).toBeVisible()
  }
})

test('army forms can be cancelled without closing the panel or sending a command', async ({ page, request }) => {
  const url = '/api/v1/worlds/m4-laboratory'
  expect((await postCommand(request, url, { id: randomUUID(), kind: 'pause' })).ok()).toBeTruthy()
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByRole('button', { name: /Arvenia · North Coast · .* personnel/ }).click()
  const army = page.getByRole('region', { name: 'Regional army' })
  const split = army.getByRole('button', { name: 'Split', exact: true }).first()
  await expect(page.locator('.inspector-header')).toHaveText('Army · North Coast')
  const input = army.getByLabel('Personnel to split off')
  let commands = 0
  page.on('request', req => { if (req.url().endsWith('/commands')) commands++ })
  await split.click()
  await expect(input).toBeFocused()
  await input.fill('1')
  await page.keyboard.press('Escape')
  await expect(input).toHaveCount(0)
  await split.click()
  await expect(input).toHaveValue('')
  await army.getByRole('button', { name: 'Cancel' }).click()
  await expect(input).toHaveCount(0)
  await expect(army).toBeVisible()
  expect(commands).toBe(0)
})

test('follows automatic journeys without offering movement orders', async ({ page, request }) => {
  const url = '/api/v1/worlds/m4-laboratory'
  for (const kind of ['pause', 'step']) expect((await postCommand(request, url, { id: randomUUID(), kind })).ok()).toBeTruthy()
  const projection = url + '?layers=16'
  const opening = await request.get(projection)
  const state = await opening.json()
  const trip = state.journeys.find(item => item.countryId === 'ARV' && item.branch === 'Land')
  expect(trip).toMatchObject({ legIndex: 0, legProgress: 0, elapsedDays: 0, purpose: 'Deployment' })
  expect(trip).not.toHaveProperty('arrivesOn')
  const roster = await (await request.get(url + '/armies/ARV/ARV-01')).json()
  expect(roster.formations.find(item => item.id === trip.formationId).movement).not.toHaveProperty('arrivesOn')
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  const marker = page.getByRole('button', { name: /Inspect journey · Arvenia · Land/ })
  await expect(marker).toHaveAttribute('title', /Arvenia · Land/)
  await marker.click()
  await expect(marker).toHaveClass(/\bselected\b/)
  const panel = page.getByRole('complementary', { name: 'Army · North Coast' })
  await expect(panel.getByRole('button', { name: /Move formation|Move fleet|Confirm transfer/ })).toHaveCount(0)
  await expect(panel.getByRole('button', { name: /Advance one day|Pause world|\+1 day|Next month/ })).toHaveCount(0)
  const tracked = panel.locator('.journeys article').filter({ hasText: 'Stop following' })
  await expect(tracked).toHaveCount(1)
  await tracked.getByRole('button', { name: 'Stop following' }).click()
  await expect(panel.locator('.journeys .tracked')).toHaveCount(0)
  await expect(page.locator('.journey-marker.selected')).toHaveCount(0)
  await panel.getByRole('button', { name: 'Follow on map' }).first().click()
  await expect(tracked).toHaveCount(1)
  await page.getByRole('region', { name: 'Simulation clock' }).getByRole('button', { name: '+1 day' }).click()
  await expect(panel.getByRole('progressbar').first()).not.toHaveAttribute('value', '0')
  await expect(page.locator('.journey-marker.selected')).toHaveCount(1)
  const conditional = projection + '&since=' + opening.headers()['x-view']
  const update = await (await request.get(conditional, { headers: { 'X-Journey-Fields': '1' } })).json()
  const legacy = await (await request.get(conditional)).json()
  const full = await (await request.get(projection)).json()
  expect(legacy.changes.journeys).toEqual(full.journeys)
  expect(update.changes.journeys).toBeUndefined()
  const index = full.journeys.findIndex(j => j.id === trip.id)
  expect(update.rows.journeys.fields[index].set).not.toHaveProperty('path')
  const restored = mergeView(state, update)
  expect(restored).toEqual(full)
  expect(restored.journeys[index].path).toBe(trip.path)
  await panel.getByText('Route and costs', { exact: false }).first().click()
  await expect(panel.getByText('Allowances', { exact: true }).first()).toBeVisible()
})

test('negotiates a territorial clause and verifies occupation stripes, cession and fictional reserve use', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  const marker = page.getByRole('button', { name: /Highlands · Nuclear reserve/ })
  await expect(marker).toHaveText('◆ 2')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('LYD')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const ceasefire = page.getByRole('region', { name: 'Ceasefire negotiations' })
  await ceasefire.getByLabel('Duration').selectOption('14')
  await ceasefire.getByLabel('Applies to').selectOption('LYD-01')
  await ceasefire.getByRole('button', { name: 'Propose ceasefire' }).click()
  await expect(ceasefire.getByText('Awaiting response', { exact: true })).toBeVisible()
  await expect(ceasefire.getByRole('button', { name: 'Accept ceasefire' })).toHaveCount(0)
  await ceasefire.getByRole('button', { name: 'View Arvenia diplomacy' }).click()
  await ceasefire.getByRole('button', { name: 'Decline ceasefire' }).click()
  await expect(ceasefire.getByText('Declined', { exact: true })).toBeVisible()
  await expect(ceasefire.getByRole('button', { name: 'Propose ceasefire' })).toBeVisible()
  await page.getByRole('button', { name: 'Close details' }).click()
  const nextMonth = page.getByRole('button', { name: 'Next month' })
  await nextMonth.click()
  await expect(page.getByTestId('simulation-date')).toHaveText('1 February 2000')
  await expect(marker).toHaveText('◆ 1')
  await expect(page.getByText('Striped regions indicate military occupation')).toBeVisible()

  const world = async () => (await request.get('/api/v1/worlds/m4-laboratory')).json()
  expect((await world()).occupations).toContainEqual(expect.objectContaining({
    regionId: 'LYD-01', sovereign: 'LYD', controller: 'ARV',
  }))
  const { features } = await (await request.get('/maps/fiction/countries.geojson')).json()
  const coordinates = features.flatMap(feature => feature.geometry.coordinates.flat())
  const longitudes = coordinates.map(([longitude]) => longitude / 360)
  const latitudes = coordinates.map(([, latitude]) => mercatorY(latitude))
  const west = Math.min(...longitudes), east = Math.max(...longitudes)
  const north = Math.min(...latitudes), south = Math.max(...latitudes)
  const canvas = await page.getByLabel('Interactive political map').boundingBox()
  const scale = Math.min((canvas.width - 96) / (east - west), (canvas.height - 230) / (south - north))
  const center = {
    x: canvas.x + canvas.width / 2 + (7 / 360 - (east + west) / 2) * scale,
    y: canvas.y + (canvas.height + 40) / 2 + (mercatorY(45) - (north + south) / 2) * scale,
  }
  // A full occupation has an opaque controller fill with a dark diagonal hatch.
  // Sample more than one stripe period so a solid gap cannot pass as a cession.
  const clip = { x: Math.round(center.x) - 20, y: Math.round(center.y) - 20, width: 40, height: 40 }
  const pixels = async () => {
    const png = await page.screenshot({ clip })
    return page.evaluate(async base64 => {
      const image = new Image()
      image.src = 'data:image/png;base64,' + base64
      await image.decode()
      const surface = new OffscreenCanvas(image.width, image.height).getContext('2d')
      surface.drawImage(image, 0, 0)
      const data = surface.getImageData(0, 0, image.width, image.height).data
      const counts = { purple: 0, green: 0, hatched: 0 }
      for (let i = 0; i < data.length; i += 4) {
        const [r, g, b] = [data[i], data[i + 1], data[i + 2]]
        if (r > g + 22 && b > g + 22) {
          counts.purple++
          if (b < 150) counts.hatched++
        }
        if (g > r + 22 && g > b + 22) counts.green++
      }
      return counts
    }, png.toString('base64'))
  }
  await expect.poll(async () => {
    const { purple, green, hatched } = await pixels()
    return green === 0 && purple > 1400 && hatched > 20 && hatched < purple / 2
  }).toBe(true)

  await country.selectOption('LYD')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Military occupation' })).toBeVisible()
  const policy = page.getByRole('region', { name: 'Nuclear diplomacy' })
  await expect(policy).toContainText('Humanitarian emergency · Industrial Valley')
  await expect(policy.getByRole('progressbar')).toHaveCount(2)
  await expect(policy.getByRole('button')).toHaveCount(0)
  const openingPolicy = await (await request.get('/api/v1/worlds/m4-laboratory/security?territory=LYD&date=2000-01-01')).json()
  expect(openingPolicy.nuclearAffairs.emergencies).toEqual([])
  expect(openingPolicy.nuclearAffairs.crises).toEqual([])
  const historyUrl = '/api/v1/worlds/m4-laboratory/security?territory=LYD'
  const history = await (await request.get(historyUrl)).json()
  const incidents = await (await request.get(historyUrl + '&view=incidents')).json()
  expect(incidents.strategicHistory).toEqual([...history.strategicHistory].reverse().slice(0, 24))
  expect(incidents.hasOlderIncidents).toBe(history.strategicHistory.length > 24)
  expect(incidents).not.toHaveProperty('defense')
  const before = encodeURIComponent(incidents.strategicHistory[0].id)
  const previous = await (await request.get(historyUrl + '&view=incidents&before=' + before)).json()
  expect(previous.strategicHistory).toEqual([...history.strategicHistory].reverse().slice(1, 25))
  const opening = await (await request.get(historyUrl + '&view=incidents&date=2000-01-01')).json()
  expect(opening.strategicHistory).toEqual([...openingPolicy.strategicHistory].reverse())
  await expect(page.getByRole('heading', { name: 'Strategic incidents' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Military', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Strategic incidents' })).toBeVisible()
  const raid = page.getByRole('listitem').filter({ hasText: 'Air raid' }).filter({ hasText: '2000-01-03' })
  await expect(raid).toContainText('1 of 1 aircraft shot down')
  await raid.getByText('Interception results', { exact: true }).click()
  await expect(raid).toContainText('chance per attempt')
  const nuclear = page.getByRole('listitem').filter({ hasText: 'Nuclear use' }).filter({ hasText: '2000-01-05' })
  await expect(nuclear).toContainText('Intercontinental missile reached its target')
  await expect(nuclear).toContainText('Industrial Valley')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  await page.getByLabel('Terms for Industrial Valley').selectOption('ReturnControl')
  await page.getByRole('button', { name: 'Propose terms' }).click()
  await expect(page.getByText('Return control to the sovereign state · Awaiting response')).toBeVisible()
  await page.getByRole('button', { name: 'Open Arvenia diplomacy' }).click()
  await page.getByRole('button', { name: 'Decline terms' }).click()
  await expect(page.getByText('Return control to the sovereign state · Declined')).toBeVisible()
  await page.getByLabel('Terms for Industrial Valley').selectOption('Cede')
  await page.getByRole('button', { name: 'Propose terms' }).click()
  await page.getByRole('button', { name: 'Open Lydia diplomacy' }).click()
  await page.getByRole('button', { name: 'Accept terms' }).click()
  await expect(page.getByText('Cede to the occupying state · Accepted')).toBeVisible()
  expect((await world()).occupations).toHaveLength(1)
  await page.getByRole('button', { name: 'Close details' }).click()
  await nextMonth.click()
  await expect(page.getByTestId('simulation-date')).toHaveText('1 March 2000')
  const transferred = await world()
  expect(transferred.occupations).toHaveLength(0)
  expect(transferred.administration).toContainEqual(expect.objectContaining({
    regionId: 'LYD-01', sovereign: 'ARV', accountingAuthority: 'ARV',
  }))
  await expect.poll(async () => {
    const { purple, green, hatched } = await pixels()
    return green === 0 && purple > 1400 && hatched === 0
  }).toBe(true)
  await country.selectOption('ARV')
  await expect(page.getByRole('combobox', { name: 'Explore region' }).locator('option[value="LYD-01"]')).toHaveCount(1)
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  await expect(page.getByText('Cede to the occupying state · Included in peace agreement')).toBeVisible()
})

test('equipment categories and subtypes have distinct silhouettes', () => {
  const kinds = new Set([...Object.keys(equipmentNames), ...Object.keys(equipmentTypeNames), 'AirDefense', 'MissileDefense'])
  const plates = new Set()
  for (const kind of kinds) {
    const plate = equipmentPlate(kind)
    expect(plate.body).toBeTruthy()
    expect(plate.brass).toBeTruthy()
    plates.add(JSON.stringify(plate))
  }
  expect(plates.size).toBe(kinds.size)
  expect(equipmentPlate('LightTanks', 'Unlisted model')).toEqual(equipmentPlate('LightTanks'))
})

test('hides empty equipment categories, groups and entire inventories', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.route('**/armies/ARV/ARV-01*', async route => {
    const response = await route.fetch()
    const army = await response.json()
    army.equipment = [{ category: 'Tanks', count: 0 }, { category: 'Aircraft', count: null, level: 50 },
      { category: 'Artillery', count: 7, groups: [
        { type: 'RocketArtillery', count: 0, techPower: 40 },
        { type: 'TowedArtillery', count: 7, techPower: 35 },
      ] }]
    await route.fulfill({ response, json: army })
  })
  await page.route('**/armies/LYD/LYD-01*', async route => {
    const response = await route.fetch()
    const army = await response.json()
    army.equipment = [{ category: 'Tanks', count: 0 }]
    army.airDefense = { systems: 0, missileDefenseSystems: 0 }
    await route.fulfill({ response, json: army })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByRole('button', { name: /Arvenia · North Coast · .* personnel/ }).click()
  const inventory = page.getByRole('table', { name: 'Equipment inventory' })
  await expect(inventory.getByRole('rowheader')).toHaveText(['Aircraft', 'Artillery'])
  await inventory.getByRole('button', { name: 'Artillery breakdown' }).click()
  await expect(inventory.getByRole('table').getByRole('rowheader')).toHaveText(['Towed artillery'])
  await page.keyboard.press('Escape')
  await page.getByRole('button', { name: /Lydia · Industrial Valley · .* personnel/ }).click()
  await expect(page.getByRole('table', { name: 'Formation roster' })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Regional equipment' })).toHaveCount(0)
  await page.route('**/security?*', async route => {
    const response = await route.fetch()
    const profile = await response.json()
    profile.equipment = profile.equipment.map(item => ({ ...item, count: 0 }))
    await route.fulfill({ response, json: profile })
  })
  await page.getByRole('button', { name: 'National military overview' }).click()
  await expect(page.getByRole('region', { name: 'Naval fleet' })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'National equipment inventory' })).toHaveCount(0)
  await expect(inventory).toHaveCount(0)
})

test('shows model inventories and keeps army snapshots read-only', async ({ page, request }) => {
  await page.setViewportSize({ width: 1440, height: 900 })
  test.setTimeout(60_000)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const badge = page.getByRole('button', { name: /Arvenia · North Coast · .* personnel/ })
  await badge.click()
  const sidebar = page.getByRole('complementary', { name: 'Army · North Coast' })
  await expect(sidebar).toBeVisible()
  await expect(page.getByRole('region', { name: 'Simulation clock' }).locator('.clock-actions')).toHaveCount(0)
  const bounds = await sidebar.boundingBox()
  expect(bounds.width).toBe(576)
  expect(bounds.x + bounds.width).toBe(page.viewportSize().width)
  await expect(page.getByRole('complementary', { name: 'Territory details' })).toHaveCount(0)
  await expect(page.getByRole('region', { name: 'World atlas' })).toHaveJSProperty('inert', false)
  const inventory = sidebar.getByRole('table', { name: 'Equipment inventory' })
  await expect(sidebar.getByRole('button', { name: 'National inventory' })).toHaveCount(0)
  await expect(sidebar.getByText('Total national force', { exact: false })).toHaveCount(0)
  const icons = new Set()
  for (const [model, count, level] of [['Bastion C3', '5', '85'], ['Cairn A1', '5', '35'], ['Rook M2', '7', '60']]) {
    const row = inventory.getByRole('row').filter({ hasText: model })
    await expect(row.getByRole('cell')).toHaveText([count, level + ' / 100'])
    const icon = row.locator('svg')
    await expect(icon).toBeVisible()
    icons.add(await icon.locator('path').evaluateAll(paths => paths.map(path => path.getAttribute('d')).join(' ')))
  }
  expect(icons.size).toBe(3)
  await expect(inventory.getByRole('rowheader', { name: 'Armored vehicles' })).toBeVisible()
  await expect(sidebar.getByRole('table', { name: 'Formation roster' }).getByText('Stationed').first()).toBeVisible()
  await expect(sidebar.getByRole('button', { name: /Move formation|Move fleet|Split|Merge/ })).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(sidebar).toHaveCount(0)
  await expect(badge).toBeFocused()

  await page.getByRole('button', { name: /Lydia · Capital Shore · .* personnel/ }).click()
  const fleet = page.getByRole('table', { name: 'Equipment inventory' })
  for (const name of ['Aircraft', 'Other surface ships', 'Aircraft carriers', 'Submarines']) {
    await expect(fleet.getByRole('rowheader', { name, exact: true }).locator('svg')).toBeVisible()
  }
  const breakdown = fleet.getByRole('button', { name: 'Aircraft breakdown' })
  await expect(breakdown).toHaveAttribute('aria-expanded', 'false')
  await breakdown.click()
  const aircraft = fleet.getByRole('table', { name: 'Aircraft tech groups' })
  await expect(aircraft.getByRole('columnheader', { name: 'Tech power' })).toBeVisible()
  const fighter = aircraft.getByRole('rowheader', { name: 'Fighters' }).first().locator('svg')
  await expect(fighter).toBeVisible()
  await expect(fighter.locator('path').first()).toHaveAttribute('d', equipmentPlate('Fighters').body)
  await breakdown.click()
  await expect(aircraft).toHaveCount(0)
  await expect(fleet.getByText('Estimated', { exact: true })).toHaveCount(0)

  await page.keyboard.press('Escape')
  await page.getByRole('button', { name: /Lydia · Industrial Valley · .* personnel/ }).click()
  const airDefense = page.getByRole('table', { name: 'Equipment inventory' }).getByRole('row').filter({ hasText: 'Air defense systems' })
  await expect(airDefense.getByRole('cell')).toHaveText(['4', '45 / 100'])
  await expect(airDefense.locator('svg')).toBeVisible()
  await expect(page.getByRole('rowheader', { name: 'Submarines', exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'National military overview' }).click()
  const national = page.getByRole('region', { name: 'Military' })
  await expect(national.getByRole('heading', { name: 'National equipment inventory' })).toBeVisible()
  await expect(national.getByRole('rowheader', { name: 'Submarines', exact: true })).toBeVisible()

  const endpoint = '/api/v1/worlds/m4-laboratory'
  const valley = await (await request.get(endpoint + '/armies/LYD/LYD-01?date=2000-01-01')).json()
  expect(valley.airDefense).toMatchObject({ systems: 4, level: 45 })
  const army = await (await request.get(endpoint + '/armies/ARV/ARV-01?date=2000-01-01')).json()
  expect(army.commandable).toBe(false)
  const order = { countryId: 'ARV', formationId: army.formations[0].id, expectedRevision: army.revision }
  for (const [kind, detail] of [
    ['army-move', { destinationRegionId: 'VES-01', personnel: 50 }],
    ['army-split', { personnel: 0 }],
    ['army-merge', { mergeWith: '' }],
  ]) {
    const response = await postCommand(request, endpoint, { id: crypto.randomUUID(), kind, army: { ...order, ...detail } })
    expect(response.status()).toBe(400)
  }
})

test('equipment investment settles automatically without a manual order panel or command', async ({ page, request }) => {
  const world = '/api/v1/worlds/m4-laboratory'
  expect((await postCommand(request, world, { id: randomUUID(), kind: 'pause' })).ok()).toBeTruthy()
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByRole('button', { name: /Arvenia · North Coast · .* personnel/ }).click()
  await expect(page.getByRole('region', { name: 'Regional army' })).toContainText('Total personnel')
  await expect(page.getByRole('region', { name: 'Equipment procurement' })).toHaveCount(0)
  const army = await (await request.get(world + '/armies/ARV/ARV-01')).json()
  expect(army).not.toHaveProperty('procurement')
  const manual = await postCommand(request, world, {
    id: randomUUID(), kind: 'equipment-buy',
    equipment: { countryId: 'ARV', regionId: 'ARV-01', type: 0, quantity: 1, techPower: 50, crewSource: 'Unallocated', expectedRevision: army.revision },
  })
  expect(manual.status()).toBe(400)
  expect((await manual.json()).errors.command).toBeDefined()
  const advance = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
  expect(advance.ok()).toBeTruthy()
  const { defense } = await (await request.get(world + '/security?territory=ARV')).json()
  expect(defense.capacity.pendingInvestments.some(item => item.millions > 0)).toBe(true)
})

test('places towns and cadastres transferred after 2000 in their opening Czech regions', async ({ request }) => {
  const { features } = await (await request.get('/maps/regions.geojson')).json()
  expect(features.find(feature => feature.properties.id === 'PGA')?.properties).toMatchObject({
    countryId: 'PHL', name: 'Lawak Island',
  })
  const regions = features.filter(feature => feature.properties.countryId === 'CZE')
  const transfers = JSON.parse(await readFile(new URL('../../data/catalogs/czech-cadastral-transfers.json', import.meta.url), 'utf8'))
  const cadastres = JSON.parse(await readFile(new URL('../../data/inputs/czech-cadastres-2015.geojson', import.meta.url), 'utf8'))
  const coverage = new Map(cadastres.features.map(feature => [String(feature.properties.kod), feature.properties.referencePoint]))
  const transferred = transfers.groups.flatMap(group => Object.keys(group.cadastres).map(code => [coverage.get(code), group.openingRegion]))
  expect(transferred).toHaveLength(21)
  for (const [point, expected] of [
    [[16.3597195, 49.3996676], 'CZ-63'],
    [[16.3219018, 49.45866465], 'CZ-63'],
    [[17.3210196, 49.8307457], 'CZ-80'],
    [[17.44698465, 49.8140692], 'CZ-80'],
    ...transferred,
  ]) {
    expect(regions.filter(feature => containsPoint(feature.geometry, point)).map(feature => feature.properties.id)).toEqual([expected])
  }
})

test('traces a cross-border energy shock and translates its cause in a controlled snapshot', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const region = snapshot.countries.find(c => c.id === 'CZE')?.regions?.find(r => r.id === 'CZ-20')
    if (region) Object.assign(region, { causeId: 'fixture-shortfall', energyCoverage: .75 })
    await route.fulfill({ response, json: snapshot })
  })
  await page.route(/\/world-2000\/event\?eventId=fixture-/, async route => {
    const id = new URL(route.request().url()).searchParams.get('eventId')
    const shortage = id === 'fixture-shortfall'
    await route.fulfill({ json: {
      id, date: '2000-01-01', type: shortage ? 'industry_shortage' : 'energy_supply_cut',
      countryId: shortage ? 'CZE' : 'DEU', regionId: shortage ? 'CZ-20' : null,
      title: shortage ? 'Industry constrained by energy supplies' : 'Energy exports disrupted',
      explanation: shortage ? 'Demand exceeded supply.' : 'Contracted deliveries were reduced by 50 % through 29 Feb 2000.',
      causeId: shortage ? 'fixture-cut' : null,
    } })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('CZ-20')
  await expect(page.getByText('Industrial energy coverage', { exact: true }).locator('..').getByRole('definition')).toHaveText('75%')
  await page.getByRole('button', { name: 'Why did these indicators change?' }).click()
  await expect(page.getByRole('heading', { name: 'Industry constrained by energy supplies' })).toBeVisible()
  await page.getByRole('button', { name: 'Trace the cause' }).click()
  await expect(page.getByRole('heading', { name: 'Energy exports disrupted' })).toBeVisible()
  await page.getByRole('button', { name: 'Preferences', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Language').selectOption('cs')
  await page.keyboard.press('Escape')
  const cause = page.locator('article.cause')
  await expect(cause.getByRole('heading')).toHaveText('Výpadek vývozu energie')
  await expect(cause).toContainText(/Smluvní dodávky byly sníženy o \d+ % do .* 2000 včetně/)
  await page.getByRole('button', { name: 'Nastavení', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Jazyk').selectOption('en')
  await page.keyboard.press('Escape')
  await expect(cause).toContainText('Contracted deliveries were reduced by')
})

test('compares matching economic months and keeps end balances separate from annual flows', () => {
  const point = (month, value) => ({ month:month+'-01', output:value, price:value/100, reservesUsd:value*10,
    income:value/2, exportsUsd:value+1, importsUsd:value+2 })
  const data = [...Array.from({ length:12 },(_,i) => point('2000-'+String(i+1).padStart(2,'0'),i+1)),
    point('2001-01',10), point('2001-02',20)]
  const [whole,partial] = economicSeries(data,true)
  expect(whole.value).toMatchObject({ month:'2000',output:78,reservesUsd:120,price:0.12 })
  expect(partial).toMatchObject({ months:2,through:'2001-02',
    value:{output:30,price:0.2,reservesUsd:200,income:15,exportsUsd:32,importsUsd:34},
    previous:{output:3,price:0.02,reservesUsd:20,income:1.5,exportsUsd:5,importsUsd:7} })
  expect(economicSeries(data.slice(1),true).at(-1).previous).toBeUndefined()
  expect(economicSeries(data,false)[12].previous).toBe(data[11])
  expect(economicSeries([data[0],data[2]],false)[1].previous).toBeUndefined()
  const comparable = matchingMonths(data)
  expect(comparable.months).toEqual(['01','02'])
  expect(economicSeries(comparable.series,true).map(x => x.value.output)).toEqual([3,30])
  expect(matchingMonths(data.slice(1))).toBeUndefined()
  expect(matchingMonths([...data.slice(0,12),point('2001-01',1),point('2001-03',2)]).series)
    .toEqual([data[0],data[2],point('2001-01',1),point('2001-03',2)])
  expect(matchingMonths(data.slice(0,12))).toBeUndefined()
  expect(data[0]).toEqual(point('2000-01',1))
})

test('explores a Czech region, checks autonomous energy deliveries and reads a saved date', async ({ page, request }) => {
  test.setTimeout(120_000)
  const consoleErrors = []
  page.on('pageerror', error => consoleErrors.push(error.message))
  await page.goto('/')
  const clock = page.getByTestId('simulation-date')
  const world = '/api/v1/worlds/world-2000'
  const start = (await (await request.get(world + '?layers=0&overview=true')).json()).date
  // Other scenarios in this suite may already have closed the first two months.
  if (start !== '2000-01-01') await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await expect(clock).toHaveText('1 January 2000')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  const territory = page.getByRole('combobox', { name: 'Explore region' })
  await territory.selectOption('CZ-20')
  await expect(page.getByRole('heading', { name: 'Central Bohemia', exact: true })).toBeVisible()
  await territory.selectOption('CZ-10')
  await expect(page.getByRole('heading', { name: 'Prague', exact: true })).toBeVisible()
  await territory.selectOption('CZ-20')

  await page.getByRole('button', { name: 'Physical', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Physical', exact: true })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('combobox', { name: 'Map indicator' }).selectOption('density')
  await expect(page.getByText('Data unavailable', { exact: true })).toBeVisible()
  await expect(page.getByRole('heading', { name: 'Central Bohemia', exact: true })).toBeVisible()

  if (start !== '2000-01-01') await page.getByRole('button', { name: 'Back to live' }).click()
  if (start < '2000-02-01') {
    await advanceUntil(request, world, '2000-02-01')
    await expect(clock).toHaveText('1 February 2000', { timeout: 25_000 })
  }
  await advanceUntil(request, world, '2000-03-01')
  await expect(clock).toHaveText('1 March 2000', { timeout: 25_000 })
  const live = await (await request.get(world + '?territory=CZ-20')).json()
  const czechia = live.countries.find(item => item.id === 'CZE')
  const centralBohemia = czechia.regions.find(item => item.id === 'CZ-20')
  expect(czechia.economyReport.month).toBe('2000-02-01')
  expect(czechia.economyReport.industries).toHaveLength(15)
  expect(czechia.economyReport.households.groups).toHaveLength(5)
  expect(centralBohemia.housing.homes).toBeGreaterThan(0)
  expect(czechia.economyReport.treasury.receipts.total).toBeGreaterThan(0)
  expect(czechia.economyReport.history.map(item => item.month)).toEqual(['2000-01-01', '2000-02-01'])
  expect(czechia.economyReport.links.series.map(item => item.month)).toEqual(['2000-01-01', '2000-02-01'])
  expect(czechia.economyReport.links.baskets).toHaveLength(5)
  expect(live.countries.filter(item => item.economyReport)).toHaveLength(1)
  expect(live.countries.filter(item => item.politics)).toHaveLength(1)
  expect(czechia.politics.order.level).toBe(czechia.regime)
  expect(czechia.politics.power.regime).toBe(czechia.regime)
  expect(czechia.politics.order.sponsor).toBeUndefined()
  expect(czechia.politics.asOf).toBe('2000-03-01')
  expect(czechia.politics.parties.find(p => p.id === 'CZ5').program.market).toBe(85)
  expect(czechia.politics.parties[0].official).toBeUndefined()
  expect(czechia.politics.turnout).toBeNull()
  const archivedEconomy = await (await request.get(world + '?territory=CZE&date=2000-01-01')).json()
  expect(archivedEconomy.countries.find(item => item.id === 'CZE').economyReport).toBeUndefined()
  expect(archivedEconomy.countries.find(item => item.id === 'CZE').politics).toBeUndefined()
  const accounts = centralBohemia.accounts
  const coverage = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 1 }).format(centralBohemia.energyCoverage)
  // The autonomous world no longer schedules a cross-border shock in February.
  expect(centralBohemia.energyCoverage).toBe(1)
  await expect(page.getByText('Industrial energy coverage', { exact: true }).locator('..').getByRole('definition')).toHaveText(coverage)
  expect(live.events.some(event => event.type === 'energy_supply_cut')).toBe(false)
  const scores = czechia.progress.review.affairs.history
  expect(scores.at(-1).on).toBe(live.date)
  expect(scores.at(-1).factors.reduce((total, f) => total + f.points, 0)).toBeCloseTo(scores.at(-1).score)

  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'February 2000 economic accounts' })).toBeVisible()
  await expect(page.getByRole('table', { name: 'Sector accounts' }).getByRole('rowheader', { name: 'Industry' })).toBeVisible()
  const regional = page.getByRole('region', { name: 'Regional economic accounts' })
  const discrepancy = regional.locator('div').filter({ has: page.getByText('Statistical discrepancy', { exact: true }) })
  await expect(discrepancy.getByRole('definition')).toHaveText('0m CZK (0m USD)')
  const number = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
  for (const [label, amount, rate] of [
    ['Production GDP', accounts.production.gdp, czechia.unitsPerDollar],
    ['Real GDP', accounts.realGdp, czechia.referenceUnitsPerDollar],
  ]) {
    const row = regional.locator('div').filter({ has: page.getByText(label, { exact: true }) })
    await expect(row.getByRole('definition')).toHaveText(number.format(amount) + 'm CZK (' + number.format(amount / rate) + 'm USD)')
  }
  await expect(page.locator('.trade-marker[title*="energy units"]')).toHaveCount(0)
  await chooseAdditionalSection(page, 'Energy')
  const energy = page.getByLabel('Energy balance')
  const detailedCoverage = new Intl.NumberFormat('en', { style: 'percent', maximumFractionDigits: 2 }).format(centralBohemia.energyCoverage)
  await expect(energy.getByText(detailedCoverage, { exact: true }).first()).toBeVisible()
  const delivery = live.energyRoutes.find(item => item.to.id === 'CZ-20' && item.contracted === 60)
  expect(delivery.delivered).toBeGreaterThan(0)
  await expect(page.getByText(new Intl.NumberFormat('en', { maximumFractionDigits: 1 }).format(delivery.delivered) + ' / 60 units', { exact: true })).toBeVisible()
  await expect(page.locator('.trade-marker')).toHaveCount(0)
  await expect(page.getByText('Energy disruption comparison', { exact: true })).toHaveCount(0)
  const archive = page.getByLabel('Saved snapshot')
  await expect(archive.getByRole('option')).toHaveText(['Live view', '1 January 2000'])
  await expect(page.getByRole('button', { name: 'Save snapshot', exact: true })).toHaveCount(0)
  await archive.selectOption('2000-01-01')
  await expect(clock).toHaveText('1 January 2000')
  await expect(page.getByRole('button', { name: '+1 day' })).toHaveCount(0)
  await expect(page.getByRole('combobox', { name: 'Simulation speed' })).toHaveCount(0)
  await expect(page.getByRole('heading', { name: 'Central Bohemia', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Back to live' }).click()
  await expect(clock).toHaveText('1 March 2000')
  await page.getByRole('combobox', { name: 'Simulation speed' }).selectOption('60')
  await page.getByRole('button', { name: 'Play' }).click()
  const pause = page.getByRole('button', { name: 'Pause' })
  await expect(pause).toBeVisible()
  try {
    await expect(clock).not.toHaveText('1 March 2000', { timeout: 25_000 })
  } finally {
    await pause.click()
    await expect(page.getByRole('button', { name: 'Play', exact: false })).toBeVisible({ timeout: 25_000 })
  }
  await page.getByRole('button', { name: '← Czechia', exact: true }).click()
  await expect(page.getByLabel('Energy balance')).toBeVisible()
  await page.getByRole('button', { name: 'Overview', exact: true }).click()
  await openMandates(page)
  await expect(page.getByText('Chamber of Deputies term', { exact: true })).toBeVisible()
  const borders = page.getByLabel('Statehood and borders')
  await borders.getByText(/Czechoslovakia ·/).click()
  await expect(borders.getByRole('term').filter({ hasText: /^Slovakia ·/ })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Baseline election law' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const politics = page.getByRole('region', { name: 'Political life' })
  await politics.getByText('Government and constitution').click()
  await expect(politics.getByText('Army loyalty', { exact: true })).toBeVisible()
  await politics.getByText('Government and constitution').click()
  await politics.getByText('Parties, seats and polls').click()
  await expect(politics.getByRole('table', { name: 'Party support' })).toBeVisible()
  await politics.getByLabel('Party profile').selectOption('CZ5')
  await expect(politics.getByRole('meter', { name: 'Economic freedom' })).toHaveAttribute('value', '85')
  await expect(politics.getByRole('meter', { name: 'Scope of government' })).toBeVisible()
  await politics.getByText('Cabinet and legislation').click()
  await expect(politics.getByRole('table', { name: 'Cabinet ministers' })).toBeVisible()
  await politics.getByText('Power and influence').click()
  await expect(politics.getByText('Political polarization', { exact: true })).toBeVisible()
  await expect(politics.getByRole('table', { name: 'Power blocs' }).getByRole('row')).toHaveCount(7)
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(page.getByRole('region', { name: 'National budget accounts' })).toBeVisible()
  await expect(page.getByLabel('National economic output').getByText('Monthly GDP')).toBeVisible()
  await expect(page.getByText('Closing cash reserve', { exact: true })).toBeVisible()
  const dashboard = page.getByRole('region', { name: 'Economic dashboard' })
  await expect(dashboard.getByText(/Monthly real GDP change/)).toBeVisible()
  const period = dashboard.getByRole('slider', { name: 'Reporting period' })
  await expect(period).toHaveAttribute('aria-valuetext', '2000-02')
  await period.press('Home')
  await dashboard.getByLabel('Economic indicator').selectOption('importsUsd')
  await expect(period).toHaveAttribute('aria-valuetext', '2000-01')
  await expect(dashboard.locator('.history .line').filter({ hasText: 'Latest report' })).toContainText('2000-02')
  const history = dashboard.locator('.history')
  await history.getByRole('button',{name:'Yearly',exact:true}).click()
  await expect(history.getByRole('button',{name:'Yearly',exact:true})).toHaveAttribute('aria-pressed','true')
  await expect(history.locator('.history-reading')).toContainText('2 / 12 months')
  await history.getByRole('button',{name:'Monthly',exact:true}).click()
  await expect(period).toHaveAttribute('aria-valuetext','2000-01')
  await dashboard.getByLabel('Economic indicator').selectOption('price')
  const price = history.locator('.history-reading strong')
  const firstPrice = await price.innerText()
  await history.getByRole('button',{name:'Next period'}).click()
  await expect(period).toHaveAttribute('aria-valuetext','2000-02')
  await expect(price).not.toHaveText(firstPrice)
  await expect(history.locator('.history-reading')).toContainText('From previous month')
  await history.getByRole('button',{name:'Previous period'}).click()
  await expect(price).toHaveText(firstPrice)
  await period.press('End')
  await expect(period).toHaveAttribute('aria-valuetext','2000-02')
  await history.getByRole('img').click({position:{x:1,y:8}})
  await expect(period).toHaveAttribute('aria-valuetext','2000-01')
  await history.getByRole('button',{name:'February 2000'}).click()
  await expect(period).toHaveAttribute('aria-valuetext','2000-02')
  await dashboard.getByText(/Industries and businesses/).click()
  await dashboard.getByLabel('Industry breakdown').selectOption({ label: 'Electronics' })
  await expect(dashboard.getByText('Operating profit', { exact: true })).toBeVisible()
  await dashboard.getByText(/Trade and suppliers/).click()
  await expect(dashboard.getByText('Opening route', { exact: true }).first()).toBeVisible()
  await dashboard.getByText('Sector tariffs', { exact: true }).first().click()
  await expect(dashboard.getByText('Invoice including duty').first()).toBeVisible()
  await dashboard.getByText(/Customs and trade disputes/).click()
  await expect(dashboard.getByText('Manufactures · 2000')).toBeVisible()
  await expectNoDataSources(dashboard)
  await expect(dashboard.getByText('Other goods · assessed')).toBeVisible()
  await expect(dashboard.getByText('Customs collected')).toBeVisible()
  await dashboard.getByText('Currency and financial stability', { exact: true }).click()
  await expect(dashboard.getByText('Funding stress · domestic')).toBeVisible()
  await expect(dashboard.getByText('Funding stress · trade partners')).toBeVisible()
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('GBR')
  await page.getByRole('button', { name: 'Overview', exact: true }).click()
  await expect(borders.getByText(/Scotland ·/)).toBeVisible()
  await borders.getByText(/United Ireland ·/).click()
  const ireland = borders.locator('details').filter({ hasText: 'United Ireland' })
  await expect(ireland.getByRole('term')).toHaveText([/^Northern Ireland ·/, /^Ireland ·/])
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(dashboard).toBeVisible()
  await archive.selectOption('2000-01-01')
  await expect(clock).toHaveText('1 January 2000')
  await expect(dashboard).toHaveCount(0)
  expect(consoleErrors).toEqual([])
})

test('shares the confirmed date across two browser tabs', async ({ context, request }) => {
  test.setTimeout(45_000)
  const first = await context.newPage()
  const second = await context.newPage()
  await Promise.all([first.goto('/'), second.goto('/')])
  const current = await (await request.get('/api/v1/worlds/world-2000')).json()
  const start = new Date(current.date + 'T00:00:00Z')
  const dateFormat = new Intl.DateTimeFormat('en-GB', { dateStyle: 'long', timeZone: 'UTC' })
  const initial = dateFormat.format(start)
  const next = new Date(start)
  next.setUTCDate(next.getUTCDate() + 1)
  const expected = dateFormat.format(next)
  await expect(first.getByTestId('simulation-date')).toHaveText(initial)
  await expect(second.getByTestId('simulation-date')).toHaveText(initial)
  await first.getByRole('button', { name: '+1 day' }).click()
  await expect(first.getByTestId('simulation-date')).toHaveText(expected, { timeout: 15_000 })
  await expect(second.getByTestId('simulation-date')).toHaveText(expected, { timeout: 15_000 })
})

test('explores historical transport infrastructure from the live atlas and the archive', async ({ page, request }) => {
  test.setTimeout(100_000)
  await page.goto('/')
  const layers = page.locator('summary').filter({ hasText: 'Map layers' })
  await layers.click()
  await page.getByRole('checkbox', { name: 'Infrastructure' }).check()
  const picker = page.getByRole('combobox', { name: 'Find infrastructure' })
  const panel = page.getByRole('region', { name: 'Infrastructure' })
  const { sites } = await (await request.get('/api/v1/worlds/world-2000/infrastructure')).json()
  for (const [label, kind] of [['Seaports', 'port'], ['Airports', 'airport']]) {
    const options = picker.locator(`optgroup[label="${label}"] option`)
    const ids = sites.filter(site => site.kind === kind).map(site => site.id).sort()
    await expect(options).toHaveCount(ids.length)
    expect(await options.evaluateAll(items => items.map(item => item.value).sort())).toEqual(ids)
  }
  await expect(picker.locator('option[value="port-kolkata"]')).toHaveText('Kolkata')
  await expect(page.locator('.infrastructure-marker')).toHaveCount(0)

  await picker.selectOption('port-wpi-28930')
  const links = panel.getByRole('button', { name: /simulated port/ })
  await expect(links).toHaveCount(2)
  await expect(links.first()).toContainText('Domestic simulated port · Germany')
  await expect(links.last()).toContainText('Foreign simulated port · Denmark')
  await layers.click()
  await links.last().click()
  await expect(page.getByLabel('Explore country')).toHaveValue('DNK')
  await expect(page.getByLabel('Explore region')).toHaveValue('DK-83')
  await page.getByRole('button', { name: '← Kiel', exact: true }).click()
  await expect(panel.getByRole('heading', { name: 'Kiel' })).toBeVisible()
  await layers.click()
  await expect(picker).toHaveValue('port-wpi-28930')
  await picker.selectOption('port-hamburg')
  await expect(panel.getByRole('heading', { name: 'Port of Hamburg', exact: true })).toBeVisible()
  await expect(panel.getByRole('button', { name: /Open terminal/ })).toBeVisible()
  await expect(panel.getByText('1,745', { exact: true })).toBeVisible()
  await expect(panel.getByText('3,750,000 TEU', { exact: true })).toBeVisible()
  await expect(panel.getByText('73,358,000 t', { exact: true })).toBeVisible()
  await expect(panel.getByText(/Burchardkai/)).toHaveCount(0)
  await expect(panel.getByRole('link')).toHaveCount(0)
  const hamburgMarker = page.getByRole('button', { name: 'Port of Hamburg', exact: true })
  await expect(hamburgMarker).toHaveCSS('min-height', '24px', { timeout: 15_000 })
  await expect(hamburgMarker).toHaveCSS('width', '24px')
  await expect(hamburgMarker).toHaveCSS('height', '24px')
  await expect(hamburgMarker).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)')
  await expect(hamburgMarker).toHaveCSS('border-width', '0px')
  await expect(hamburgMarker.locator('img')).toHaveJSProperty('naturalWidth', 48)
  await layers.click()
  await hamburgMarker.hover()
  await expect(hamburgMarker).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)')
  await panel.getByRole('button', { name: 'Territory details' }).click()
  await hamburgMarker.click()
  await expect(panel.getByRole('heading', { name: 'Port of Hamburg', exact: true })).toBeVisible()

  await layers.click()
  await picker.selectOption('port-singapore')
  await expect(panel.getByRole('heading', { name: 'Port of Singapore', exact: true })).toBeVisible()
  await expect(panel.getByText('11,286', { exact: true })).toBeVisible()
  await expect(panel.getByText(/Tanjong Pagar/)).toHaveCount(0)

  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await expect(page.getByText('Archived snapshot', { exact: true })).toBeVisible()
  await expect(page.getByTestId('simulation-date')).toHaveText('1 January 2000')
  await picker.selectOption('airport-prague-ruzyne')
  await expect(panel.getByRole('heading', { name: 'Prague-Ruzyn\u011B Airport' })).toBeVisible()
  await expect(panel.getByText('516,667', { exact: true })).toBeVisible()
  await expect(panel.getByText('By car · 39 km')).toBeVisible()
  await expect(panel.getByText('Passengers handled')).toHaveCount(0)
  await layers.click()
  await panel.getByRole('button', { name: 'Territory details' }).click()
  await page.getByRole('button', { name: 'Prague-Ruzyně Airport', exact: true }).click()
  await expect(panel.getByText('516,667', { exact: true })).toBeVisible()
  await panel.getByRole('button', { name: 'Show all connections' }).click()
  await expect(panel.getByRole('button', { name: /London Heathrow/ })).toBeVisible()
  await panel.getByRole('button', { name: /Open terminal/ }).click()
  await expect(page.getByRole('table', { name: 'Terminal capacity' })).toContainText('516,667')
  await page.getByRole('button', { name: '← Prague-Ruzyně Airport' }).click()
  await expect(panel.getByText('516,667', { exact: true })).toBeVisible()
  await layers.click()
  await picker.selectOption('airport-nas')
  await expect(panel.getByText('Nearest passenger terminals')).toBeVisible()
  await expect(panel.getByText('Monthly passenger capacity')).toHaveCount(0)
  await picker.selectOption('airport-hong-kong-chek-lap-kok')
  await expect(panel.getByText(/Chek Lap Kok, Hong Kong/)).toBeVisible()
  await expect(panel.getByText('29,733,000', { exact: true })).toBeVisible()
  await picker.selectOption('airport-atl')
  await expect(panel.getByRole('heading', { name: 'Hartsfield Atlanta International Airport' })).toBeVisible()
  await expect(panel.getByText('77,940,000', { exact: true })).toBeVisible()
  await expect(panel.getByText('38,136,866', { exact: true })).toBeVisible()
  await picker.selectOption('airport-stn')
  await expect(panel.getByRole('heading', { name: 'London Stansted Airport' })).toBeVisible()
  await expect(panel.getByText('9,447,258', { exact: true })).toBeVisible()
  await expect(panel.getByText('135,675', { exact: true })).toBeVisible()
  await picker.selectOption('rail-prague-main')
  await expect(panel.getByRole('heading', { name: 'Prague Main Railway Station' })).toBeVisible()
  await picker.selectOption('canal-suez')
  await expect(panel.getByRole('heading', { name: 'Suez Canal' })).toBeVisible()

  await expect(page.getByRole('combobox', { name: 'Scenario' })).toHaveValue('world-2000')
  expect((await request.get('/api/v1/worlds/demo')).status()).toBe(404)
})

test('warms a country on hover but validates its version before displaying it', async ({ page }) => {
  test.setTimeout(60_000)
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ saver: false, reduced: true, tourDone: true }))
  })
  await page.goto('/')
  await expect(page.locator('.national-summary').first()).toBeAttached()
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const { x, y } = projectWorldPoint([-64, -35], bounds)
  const argentina = response => {
    const url = new URL(response.url())
    return url.pathname === '/api/v1/worlds/world-2000' && url.searchParams.get('territory') === 'ARG'
  }
  const warm = page.waitForResponse(argentina)
  await page.mouse.move(x, y)
  await expect(page.locator('.country-peek')).toContainText('Argentina')
  const token = (await warm).headers()['x-view']
  expect(token).toBeTruthy()
  await expect(page.locator('.country-picker')).toHaveValue('')
  const validated = page.waitForResponse(argentina)
  await page.mouse.click(x, y)
  const response = await validated
  expect(new URL(response.url()).searchParams.get('since')).toBe(token)
  expect(response.status()).toBe(304)
  await expect(page.getByRole('heading', { name: 'Argentina', exact: true })).toBeVisible()
})

test('power saving keeps hover previews local', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('geo.atlas.v1', JSON.stringify({ saver: true, tourDone: true }))
  })
  const requests = []
  page.on('request', request => {
    const url = new URL(request.url())
    if (url.pathname === '/api/v1/worlds/world-2000' && url.searchParams.has('territory')) requests.push(url)
  })
  await page.goto('/')
  await expect(page.locator('.national-summary').first()).toBeAttached()
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const { x, y } = projectWorldPoint([-64, -35], bounds)
  await page.mouse.move(x, y)
  await expect(page.locator('.country-peek')).toContainText('Argentina')
  await page.waitForTimeout(600)
  expect(requests).toEqual([])
})

test('places map names inside territories and keeps the text selectable', async ({ page }) => {
  await useBasemapOnly(page)
  test.setTimeout(60_000)
  const namesLoaded = page.waitForResponse(mapResponse('country-labels.geojson'), { timeout: 20_000 })
  const polygonsLoaded = page.waitForResponse(tileResponse('countries'), { timeout: 20_000 })
  const directoryLoaded = page.waitForResponse(mapResponse('atlas.json'), { timeout: 20_000 })
  const subdivisionsLoaded = page.waitForResponse(mapResponse('region-labels.geojson'), { timeout: 40_000 })
  const regionPolygonsLoaded = page.waitForResponse(tileResponse('regions'), { timeout: 40_000 })
  const document = await page.goto('/')
  expect(document?.headers()['cache-control']).toBe('no-cache')
  const [names, polygons, directory] = await Promise.all([namesLoaded, polygonsLoaded, directoryLoaded])
  const revision = response => new URL(response.url()).searchParams.get('v')
  const atlasRevision = revision(polygons)
  expect(atlasRevision).toMatch(/^[a-f0-9]{16}$/)
  expect(revision(names)).toBe(atlasRevision)
  expect(revision(directory)).toBe(atlasRevision)
  const countries = await names.json()
  expect(countries.features).toHaveLength(198)
  const brazil = countries.features.find(feature => feature.properties.id === 'BRA')
  const chile = countries.features.find(feature => feature.properties.id === 'CHL')
  expect(brazil.properties.size).toBeGreaterThan(chile.properties.size)
  expect(Math.abs(chile.properties.angle)).toBeGreaterThan(45)

  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const position = projectWorldPoint(brazil.geometry.coordinates, bounds)
  await expect.poll(async () => {
    await page.mouse.click(position.x, position.y)
    return page.getByRole('heading', { name: 'Brazil', exact: true }).isVisible()
  }).toBe(true)
  await expect(page.getByRole('button', { name: 'Brazil', exact: true })).toHaveCount(0)
  await page.waitForTimeout(500)
  const argentina = projectWorldPoint([-64, -35], bounds)
  await page.mouse.click(argentina.x, argentina.y)
  await expect(page.getByRole('heading', { name: 'Argentina', exact: true })).toBeVisible()

  await page.getByRole('combobox', { name: 'Territory level' }).selectOption('region')
  const [subdivisionLabels, regionPolygons] = await Promise.all([subdivisionsLoaded, regionPolygonsLoaded])
  expect(revision(subdivisionLabels)).toBe(atlasRevision)
  expect(revision(regionPolygons)).toBe(atlasRevision)
  const subdivisions = await subdivisionLabels.json()
  expect(subdivisions.features).toHaveLength(3470)
  expect(subdivisions.features.find(feature => feature.properties.id === 'CZ-10').properties.text).toBe('Prague')
  expect(subdivisions.features.find(feature => feature.properties.id === 'GB-LONDON').properties.name).toBe('Greater London')
})

test('withholds old map labels while coarser tiles load after rapid zoom out', async ({ page }) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  await page.addInitScript(() => {
    const postMessage = Worker.prototype.postMessage
    const pending = []
    window.countryLabelTiles = {
      held: false,
      get pending() { return pending.length },
      release() {
        this.held = false
        for (const send of pending.splice(0)) send()
      },
    }
    Worker.prototype.postMessage = function (message, ...options) {
      const send = () => postMessage.call(this, message, ...options)
      // MapLibre sends these messages to build the symbol layout for new or changed tiles.
      if (window.countryLabelTiles.held && ['LT', 'RT'].includes(message?.type) && message.data?.source === 'country-labels') {
        pending.push(send)
      } else {
        send()
      }
    }
  })
  const namesLoaded = page.waitForResponse(mapResponse('country-labels.geojson'))
  await page.goto('/')
  await namesLoaded
  await page.getByRole('combobox', { name: 'Territory level' }).selectOption('country')
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const focus = projectWorldPoint([29, 49], bounds)
  // Sample the same country name at both scales. The anti-aliased edge of
  // a neighbouring border can otherwise have exactly the colour of the ink.
  const clip = { x: Math.round(focus.x) - 50, y: Math.round(focus.y) - 16, width: 100, height: 32 }
  const labelPixels = async () => {
    const png = await page.screenshot({ clip })
    return page.evaluate(async base64 => {
      const image = new Image()
      image.src = 'data:image/png;base64,' + base64
      await image.decode()
      const canvas = new OffscreenCanvas(image.width, image.height).getContext('2d')
      canvas.drawImage(image, 0, 0)
      const pixels = canvas.getImageData(0, 0, image.width, image.height).data
      let total = 0
      for (let index = 0; index < pixels.length; index += 4) {
        // Dark ink (#223136) blended with the ivory halo (#f5efdd).
        const r = pixels[index], g = pixels[index + 1], b = pixels[index + 2]
        const blend = (r - 34) / 211
        if (r >= 32 && r < 100 && Math.abs(g - 49 - 190 * blend) <= 1 && Math.abs(b - 54 - 167 * blend) <= 1) total++
      }
      return total
    }, png.toString('base64'))
  }

  await page.mouse.move(focus.x, focus.y)
  for (let step = 0; step < 3; step++) {
    await page.mouse.wheel(0, -900)
    await page.waitForTimeout(300)
  }
  await expect.poll(labelPixels, { timeout: 15_000 }).toBeGreaterThan(10)
  await page.evaluate(() => { window.countryLabelTiles.held = true })
  await page.mouse.wheel(0, 900)
  await expect.poll(() => page.evaluate(() => window.countryLabelTiles.pending), { timeout: 15_000 }).toBeGreaterThan(0)
  await expect.poll(labelPixels, { timeout: 15_000 }).toBe(0)
  await page.evaluate(() => window.countryLabelTiles.release())
  await expect.poll(labelPixels, { timeout: 15_000 }).toBeGreaterThan(10)
})

test('the enacted budget and tax brackets remain available before the first payment', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Tax')
  const taxes = page.getByRole('region', { name: 'Tax system' })
  await expect(taxes).toBeVisible()
  await expect(taxes.getByText('Annual personal allowance')).toBeVisible()
  await expect(taxes.getByText('Separate fund', { exact: true })).toBeVisible()
  await expect(taxes.getByText('Health contributions to the state budget')).toHaveCount(0)
  const brackets = taxes.locator('details').filter({ hasText: 'Annual income tax brackets' })
  await expect(brackets.getByRole('definition').first()).toBeVisible()
  await expect(brackets.getByRole('definition').nth(3)).toBeVisible()
  await expectNoDataSources(taxes)
  await page.getByRole('button', { name: 'Annual budget and monthly accounts' }).click()
  const statement = page.getByRole('region', { name: 'Annual budget', exact: true })
  const select = statement.getByRole('combobox', { name: 'Accounting period' })
  await expect(select).toHaveValue('current')
  await expect(statement.locator('.row.main')).toHaveCount(3)
  await statement.getByRole('button', { name: 'Budget law', exact: true }).click()
  await expect(statement.getByText('Budget in force since')).toBeVisible()
  await expectNoDataSources(statement)
  const monthly = select.locator('option[value^="m"]')
  if (await monthly.count()) {
    await select.selectOption(await monthly.first().getAttribute('value'))
    await expect(statement.getByRole('button', { name: 'Budget law' })).toHaveCount(0)
    await statement.getByRole('button', { name: 'Payments and debt' }).click()
    await expect(statement.locator('.funding')).toBeVisible()
  }
})

test('pension roll and health insurance reconcile on the mobile budget in Czech', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?layers=0&territory=ESP&panel=economy')).json()
  const data = view.countries.find(c => c.id === 'ESP').publicAccounts
  const p = data.months.at(-1)
  expect(p.pensionRoll.recipientMonths).toBe(p.pensionRoll.recipients)
  expect(p.insuredHealth).toBeGreaterThan(0)
  expect(p.insuredHealth).toBeLessThanOrEqual(p.localServices)
  const taxView = await (await request.get(world + '?layers=0&territory=ESP&panel=tax')).json()
  const taxBook = taxView.countries.find(c => c.id === 'ESP').publicAccounts
  expect(taxBook.months).toEqual([])
  expect(taxBook.taxes.month).toBe(p.first)
  expect(taxBook.taxes.insuredHealth).toBe(p.insuredHealth)
  expect(p.insuredPensions).toBeGreaterThan(0)
  expect(p.pensionRoll.paid).toBeCloseTo(p.insuredPensions + p.charges.chapters[9].other
    + (p.openingOverdue?.[9] ?? 0) - (p.overdue?.[9] ?? 0), 6)
  expect(data.law.retirement.schedule ?? null).toBeNull()

  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Vybrat stát' })
  await country.selectOption('ESP')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  const period = panel.getByRole('combobox', { name: 'Účetní období' })
  await period.selectOption('m' + p.first)
  await panel.getByText(/^Mimo státní rozpočet/).click()
  const care = panel.getByText('Péče ze zdravotního pojištění')
  await expect(care).toBeVisible()
  const payment = await care.locator('..').getByRole('definition').innerText()
  await expect(panel.getByText('Důchody ze sociálního pojištění')).toBeVisible()
  await panel.getByText(/^Vyplacené důchody/).click()
  await expect(panel.getByText('Průměrný měsíční důchod')).toBeVisible()
  await expect(panel.getByText('Hrazeno přímo ze sociálního pojištění')).toBeInViewport()
  const chapter = panel.locator('details').filter({ has: page.getByText('Výdaje podle kapitol', { exact: true }) })
  await chapter.locator('summary').click()
  await expect(chapter.locator('.row:not(.heading)').first()).toBeInViewport({ ratio: .95 })
  await expect(panel.locator('.beneficiaries dd').first()).toHaveText(
    new Intl.NumberFormat('cs-CZ').format(p.pensionRoll.recipients))
  await expectNoDataSources(panel)
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)

  const nav = page.getByRole('group', { name: 'Sekce území' })
  const finances = nav.getByRole('button', { name: 'Veřejné finance a daně', exact: true })
  if (!await finances.isVisible()) await nav.getByLabel('Další sekce').click()
  await finances.click()
  const taxes = page.getByRole('region', { name: 'Daňový systém' })
  await expect(taxes.getByText('Samostatný fond')).toBeVisible()
  await expect(taxes.getByText('Pojistné na důchody mimo státní rozpočet')).toBeVisible()
  const insured = taxes.locator('dt').filter({ hasText: 'Péče ze zdravotního pojištění' })
  // Other scenarios may already have advanced the shared world past January.
  const closedMonth = new Intl.DateTimeFormat('cs-CZ', { month: 'long', year: 'numeric', timeZone: 'UTC' })
    .format(new Date(p.first + 'T00:00:00Z'))
  await expect(insured).toHaveText('Péče ze zdravotního pojištění · ' + closedMonth)
  await expect(insured.locator('..').getByRole('definition')).toHaveText(payment)
  expect(await taxes.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('sovereign assets and zero pension coverage stay distinct from revenue and missing data', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?layers=0&territory=NOR&panel=economy')).json()
  const data = view.countries.find(c => c.id === 'NOR').publicAccounts
  const p = data.months.at(-1)
  expect(data.law.reserve.established).toBe(1990)
  expect(p.fund.openingUsd).toBeGreaterThan(0)
  expect(p.fund.closingUsd).toBeCloseTo(p.fund.openingUsd + p.fund.investmentUsd + p.fund.returnUsd, 6)
  expect(p.fund.cash).toBeLessThanOrEqual(p.cash)
  expect(p.resourceDividends ?? 0).toBeLessThanOrEqual(p.charges.revenue.dividends)
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Vybrat stát' })
  await country.selectOption('NOR')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  await panel.getByRole('button', { name: 'Schvalování' }).click()
  await panel.getByText('Stabilizační fond · 1990').click()
  await expect(panel.getByText('Měsíční limit čerpání portfolia')).toBeVisible()
  await panel.getByRole('button', { name: 'Platby a dluh' }).click()
  await panel.getByText('Státní rezervy', { exact: true }).click()
  await expect(panel.getByText('Reinvestovaný výnos')).toBeVisible()
  await expect(panel.getByText('Portfolio na konci období')).toBeVisible()
  await expectNoDataSources(panel)
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await page.getByRole('button', { name: 'Zavřít podrobnosti' }).click()
  await country.selectOption('LBN')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  await panel.getByText(/^Vyplacené důchody/).click()
  await expect(panel.locator('.beneficiaries dd').first()).toHaveText('0')
  await expect(panel.getByText('Průměrný měsíční důchod')).toHaveCount(0)
  await expect(panel.locator('.beneficiaries')).not.toContainText(/NaN|Infinity/)
})

test('research shows settled public bills and previous sector gains without pending results', async ({ page, request }) => {
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-02-01')
  await useBasemapOnly(page)
  const data = await (await request.get('/api/v1/worlds/world-2000?territory=CZE')).json()
  const current = data.countries.find(c => c.id === 'CZE').technologyProgress
  expect(current.research.through).toBeTruthy()
  expect(current.research.through < data.date).toBe(true)
  expect(current.research.governmentShare ?? current.research.review?.governmentShare).toBeGreaterThan(0)
  expect(current).not.toHaveProperty('financedResults')
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const tech = snapshot.countries.find(c => c.id === 'CZE').technologyProgress
    tech.research = { through: current.research.through, months: 1, outputShare: .014, governmentShare: .005,
      unpaidShare: .15, review: { year: Number(snapshot.date.slice(0, 4)) - 1, months: 12, outputShare: .013,
        governmentShare: .004, partners: 12, restricted: 2,
        industry: { researchGain: .021, transferGain: .032, partner: 'DEU', contactMonths: 8 },
        services: { researchGain: .013, transferGain: .014, partner: 'AUT', contactMonths: 11 } } }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Economy')
  const tech = page.locator('.research-ledger')
  const funds = tech.getByRole('table', { name: 'Research funding as a share of GDP' })
  await expect(funds.getByRole('row', { name: /Other funding/ })).toContainText('0.9%')
  await expect(tech).toContainText('15%')
  await expect(tech).toContainText('Germany')
  await expect(tech).toContainText('Austria')
  await expect(tech).toContainText('3.2%')
  await expectNoDataSources(tech)
  await page.setViewportSize({ width: 350, height: 750 })
  await expect.poll(() => tech.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
})

test('long-term development compares settled years and opens recovery maps', async ({ page, request }) => {
  test.setTimeout(120_000)
  const url = '/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-02-01')
  const result = await (await request.get(url + '?layers=0&territory=CZE&metric=learningGap')).json()
  const history = result.countries.find(c => c.id === 'CZE').progress.history
  const p = history.current
  expect(p.through < result.date).toBe(true)
  expect(p.population).toBe(p.openingPopulation + p.births - p.deaths + p.netMigration + p.territoryChange + p.otherChange)
  expect(Object.values(result.regionValues).some(v => v > 0)).toBe(true)
  expect(Object.values(result.regionValues).some(v => v === 0)).toBe(true)
  const opening = await (await request.get(url + '?layers=0&date=2000-01-01&metric=learningGap')).json()
  expect(Object.values(opening.regionValues).every(v => v == null)).toBe(true)
  const region = await (await request.get(url + '?layers=0&territory=CZ-10&metric=returnRisk')).json()
  expect(region.regionValues['CZ-10']).toBeGreaterThanOrEqual(0)
  expect(region.regionValues['CZ-10']).toBeLessThanOrEqual(100)
  const district = region.countries.find(c => c.id === 'CZE').regions.find(r => r.id === 'CZ-10').district
  expect(district).not.toHaveProperty('treasury')
  expect(district.recovery ?? {}).not.toHaveProperty('cohorts')
  await useBasemapOnly(page)
  // Exercise an earlier completed year and a break in the measured territory
  // without moving the shared timeline forward for other tests.
  const previous = String(Number(p.through.slice(0, 4)) - 1)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const progress = snapshot.countries.find(c => c.id === 'CZE').progress
    if (progress?.history) {
      progress.history.years = [{ ...p, through: previous + '-12-31', months: 12, population: p.population - 1200 }]
      progress.history.current.boundaryChange = true
      progress.history.current.territoryChange = 1200
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('CZE')
  await chooseAdditionalSection(page, 'Development')
  const panel = page.locator('.long-term')
  await panel.locator('summary').click()
  await expect(panel.getByRole('table', { name: 'Development by year' })).toBeVisible()
  await expect(panel.locator('.boundary')).toContainText('area covered')
  await panel.getByRole('button', { name: 'Ages 65+', exact: true }).click()
  await expect(panel.getByRole('img')).toHaveAccessibleName(/Ages 65/)
  await panel.getByLabel('Development year').selectOption(previous)
  await expect(panel.locator('.boundary')).toHaveCount(0)
  await expect(panel.locator('.maps')).toHaveCount(0)
  await panel.getByLabel('Development year').selectOption('')
  await expectNoDataSources(panel)
  const map = page.waitForResponse(r => r.ok() && new URL(r.url()).searchParams.get('metric') === 'learningGap')
  await panel.getByRole('button', { name: 'Map missed schooling' }).click()
  await map
  await page.setViewportSize({ width: 350, height: 750 })
  await expect.poll(() => panel.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
})

test('opens territorial governments and live accounts from the territory list', async ({ page, request }) => {
  test.setTimeout(180_000)
  await page.goto('/')
  const neutral = await (await request.get('/maps/neutral.geojson')).json()
  expect(neutral.features).toHaveLength(5)
  expect(neutral.features.some(feature => ['KOS', 'SAH', 'TWN', 'COK', 'NIU'].includes(feature.properties.id))).toBe(false)
  const world = await (await request.get('/api/v1/worlds/world-2000')).json()
  if (world.date < '2000-02-01') {
    await page.getByRole('button', { name: 'Next month' }).click()
    await expect(page.getByTestId('simulation-date')).toHaveText('1 February 2000', { timeout: 120_000 })
  }
  const territories = page.getByRole('combobox', { name: 'Explore country' })
  await territories.selectOption('SAH')
  const details = page.getByRole('complementary', { name: 'Territory details' })
  await expect(details.getByRole('heading', { name: 'Western Sahara', exact: true })).toBeVisible()
  await expect(details.getByText('Polisario Front', { exact: true }).first()).toBeVisible({ timeout: 40_000 })
  await details.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(details.getByRole('region', { name: 'National budget accounts' })).toBeVisible()

  await expect(territories.locator('option[value="KOS"]')).toHaveText('Kosovo · UN administration')
  await territories.selectOption('KOS')
  await expect(details.getByRole('heading', { name: 'Kosovo', exact: true })).toBeVisible()
  await chooseAdditionalSection(page, 'Overview')
  await expect(details.getByText('United Nations Interim Administration Mission (UNMIK)', { exact: true })).toBeVisible()
  await expect(details.locator('.territorial-mandate dd')).toHaveText(['Federal Republic of Yugoslavia', 'UNMIK', 'KFOR'])
  await expect(details.locator('.territory-title .flag use')).toHaveAttribute('href', /#flag-un$/)
  await page.getByRole('combobox', { name: 'Map indicator' }).selectOption('regime')
  await expect(page.getByText('Special administration', { exact: true })).toBeVisible()
  await territories.selectOption('TWN')
  await expect(details.getByRole('heading', { name: 'Taiwan', exact: true })).toBeVisible()
  await expect(details.locator('.territorial-mandate')).toHaveCount(0)
  const mandates = details.locator('details').filter({ hasText: 'Elections and mandates' })
  await expandSection(mandates)
  await expect(mandates.getByText('Kuomintang', { exact: true }).first()).toBeVisible()
})

test('culture and sport show settled payments, local facilities and comparable country scores', async ({ request, page }) => {
  test.setTimeout(180_000)
  const base = '/api/v1/worlds/world-2000'
  const snapshot = await (await request.get(base + '/rankings')).json()
  if (snapshot.date < '2000-02-01') {
    const { csrfToken } = await (await request.get('/api/v1/session')).json()
    const result = await request.post(base + '/commands', {
      headers: { 'X-WorldSim-CSRF': csrfToken }, data: { id: randomUUID(), kind: 'month' }, timeout: 120_000,
    })
    expect(result.ok()).toBe(true)
  }
  const { rows } = await (await request.get(base + '/rankings')).json()
  const metrics = ['cultureAccess', 'sportStrength', 'sportParticipation', 'softPower']
  for (const id of ['CZE', 'BRA', 'JPN']) {
    const country = rows.find(row => row.id === id)
    for (const metric of metrics) {
      expect(country[metric]).toBeGreaterThan(0)
      expect(country[metric]).toBeLessThanOrEqual(100)
    }
  }
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1',
    JSON.stringify({ reduced: true, tourDone: true, language: 'en' })))
  await page.goto('/')
  await page.locator('.country-picker').selectOption('CZE')
  const section = page.locator('.territory-overview details').filter({ has: page.getByText('Culture and sport', { exact: true }) })
  await section.locator('summary').click()
  await expect(section).toContainText('Soft power')
  await expect(section).toContainText('Sport grants')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('CZ-10')
  await expect(page.locator('.territory-title h2')).toContainText('Prague')
  await expect(section).toContainText('Sports facilities')
  await expect(section).not.toContainText('Soft power')
  await page.locator('.timeline').getByRole('button', { name: 'Rankings' }).click()
  const selector = page.locator('dialog.journal').getByLabel('Rank by')
  for (const metric of metrics) {
    await selector.selectOption(metric)
    await expect(selector).toHaveValue(metric)
  }
})

test('loads 500 rivers in descending length order and can hide the layer', async ({ page }) => {
  const riversLoaded = page.waitForResponse(tileResponse('rivers'), { timeout: 20_000 })
  await page.goto('/')
  await riversLoaded
  const { features } = await (await page.request.get('/maps/rivers.geojson')).json()
  expect(features).toHaveLength(500)
  expect(features.map(feature => feature.properties.rank)).toEqual(Array.from({ length: 500 }, (_, index) => index + 1))
  const lengths = features.map(feature => feature.properties.lengthKm)
  expect(lengths).toEqual(lengths.toSorted((a, b) => b - a))
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  const rivers = page.getByRole('checkbox', { name: 'Rivers', exact: true })
  await expect(rivers).toBeChecked()
  await rivers.uncheck()
  await expect(rivers).not.toBeChecked()
})

test('wraps horizontal drags and keeps countries aligned', async ({ page }) => {
  await useBasemapOnly(page)
  const namesLoaded = page.waitForResponse(mapResponse('country-labels.geojson'), { timeout: 20_000 })
  await page.goto('/')
  await namesLoaded
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const width = projectWorldPoint([180, 0], bounds).x - projectWorldPoint([-180, 0], bounds).x

  async function drag(distance) {
    while (Math.abs(distance) > 0) {
      const displacement = Math.sign(distance) * Math.min(Math.abs(distance), Math.floor(bounds.width / 2))
      const middle = bounds.x + bounds.width / 2
      const y = bounds.y + bounds.height * 0.69
      await page.mouse.move(middle - displacement / 2, y)
      await page.mouse.down()
      await page.mouse.move(middle + displacement / 2, y, { steps: 2 })
      // Let the drag-inertia samples expire before releasing the pointer.
      await page.waitForTimeout(180)
      await page.mouse.up()
      distance -= displacement
    }
  }

  await drag(Math.round(width) + 60)
  await drag(-Math.round(width) - 100)

  const brazil = projectWorldPoint([-54.6, -9.1], bounds)
  await page.mouse.click(brazil.x - 40, brazil.y)
  await expect(page.getByRole('heading', { name: 'Brazil', exact: true })).toBeVisible()
})

test('starts with a full viewport and shows live accounts for countries worldwide', async ({ page, request }) => {
  test.setTimeout(60_000)
  const worldUrl = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(worldUrl)).json()
  if (opening.date < '2000-02-01') {
    const settled = await postCommand(request, worldUrl, { id: randomUUID(), kind: 'month' })
    expect(settled.ok()).toBe(true)
  }
  const subdivisions = page.waitForResponse(tileResponse('regions'), { timeout: 40_000 })
  await page.goto('/')
  const atlas = page.getByLabel('Interactive political map')
  await expect(atlas).toBeVisible()
  const bounds = await atlas.boundingBox()
  expect(bounds).toMatchObject({ x: 0, y: 0, ...page.viewportSize() })
  await expect(page.getByRole('complementary', { name: 'Territory details' })).toHaveCount(0)
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await expect(countries.locator(':scope > option')).toHaveCount(199)
  await expect(countries.locator('optgroup option')).toHaveCount(5)
  await countries.selectOption('JPN')
  await expect(page.getByRole('heading', { name: 'Japan', exact: true })).toBeVisible()
  await expect(page.locator('.ledger-strip').getByRole('button', { name:/^Population .+ #/ })).toBeVisible()
  const details = page.getByRole('complementary', { name: 'Territory details' })
  const indicators = details.getByRole('region', { name: 'Key indicators' })
  await expect(indicators.locator('[data-indicator="population"] dd')).toHaveText(/\d/)
  await expect(indicators.getByText('Nominal GDP per capita', { exact: true })).toBeVisible()
  await expect(indicators.getByText('Population', { exact: true })).toBeVisible()
  await expect(details.getByRole('region', { name: 'Government', exact: true })).toBeVisible()
  await expect(details.getByText(/Annualized|2000 USD/)).toHaveCount(0)
  await chooseAdditionalSection(page, 'Economy')
  const budget = page.getByRole('region', { name: 'National budget accounts' })
  await expect(budget).toBeVisible()
  await expect(budget.getByText('Average interest rate on outstanding debt', { exact: true })).toBeVisible()
  await expect(budget.getByText('Access to new borrowing', { exact: true })).toBeVisible()
  await chooseAdditionalSection(page, 'Energy')
  await expect(page.getByLabel('Energy balance')).toBeVisible()
  await chooseAdditionalSection(page, 'Tax')
  await expect(page.getByLabel('Current taxes')).toBeVisible()
  await expect(page.getByText('Income tax projection', { exact: true })).toHaveCount(0)
  await expect(page.getByRole('link')).toHaveCount(0)
  await page.getByRole('combobox', { name: 'Territory level' }).selectOption('region')
  await subdivisions
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('JP-13')
  await expect(page.getByRole('heading', { name: /Tokyo/ })).toBeVisible()
  await expect(page.getByLabel('Current taxes')).toBeVisible()
  await chooseAdditionalSection(page, 'Overview')
  await expect(indicators.getByText('Population', { exact: true })).toBeVisible()
  await expect(details.getByRole('region', { name: 'Government', exact: true })).toHaveCount(0)
  await chooseAdditionalSection(page, 'Economy')
  await expect(page.getByRole('region', { name: 'Regional economic accounts' })).toBeVisible()
  await countries.selectOption('KEN')
  await expect(page.getByRole('heading', { name: 'Kenya', exact: true })).toBeVisible()
  await chooseAdditionalSection(page, 'Economy')
  await expect(page.getByRole('region', { name: 'National budget accounts' })).toBeVisible({ timeout: 15_000 })

  const world = await (await request.get('/api/v1/worlds/world-2000')).json()
  expect(world.countries).toHaveLength(198)
  expect(world.countries.every(country => country.regions.length === 0)).toBe(true)
  const unitedStates = world.countries.find(country => country.id === 'USA')
  const kenya = world.countries.find(country => country.id === 'KEN')
  expect(unitedStates.employment).not.toBeCloseTo(kenya.employment, 3)
  expect(unitedStates.purchasingPower).toBeGreaterThan(kenya.purchasingPower)
  expect(unitedStates.satisfaction).not.toBeCloseTo(kenya.satisfaction, 1)
  expect((await request.get('/api/v1/worlds/world-2000/tax-projection?rate=.4&referenceRate=.3')).status()).toBe(404)

  await expect(page.getByRole('button', { name: 'Political', exact: true })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: 'Reset world view' }).click()
  await expect(countries).toHaveValue('KEN')
  await expect(page.getByRole('region', { name: 'National budget accounts' })).toBeVisible()
  await page.getByRole('button', { name: 'Close details' }).click()
  await expect(page.getByRole('complementary', { name: 'Territory details' })).toHaveCount(0)
})

test('atlas features retain country colours, Tokyo ownership and the Czech regional outline', async ({ request }) => {
  const divisions = (await (await request.get('/maps/regions.geojson')).json()).features
  const tokyo = divisions.find(feature => feature.properties.id === 'JP-13')
  expect(tokyo.properties.countryId).toBe('JPN')
  const { features } = await (await request.get('/maps/countries.geojson', { timeout: 20_000 })).json()
  expect(features).toHaveLength(198)
  expect(new Set(features.map(feature => feature.properties.color)).size).toBe(features.length)
  const czechia = features.find(feature => feature.properties.id === 'CZE')
  const localRegions = divisions.filter(feature => feature.properties.countryId === 'CZE')
  expect(localRegions).toHaveLength(14)
  const edges = new Map()
  for (const feature of localRegions) {
    for (const edge of polygonEdges(feature.geometry)) edges.set(edge, (edges.get(edge) ?? 0) + 1)
  }
  const exterior = [...edges].filter(([, count]) => count === 1).map(([edge]) => edge).sort()
  expect(polygonEdges(czechia.geometry).sort()).toEqual(exterior)
})

test('diplomacy distinguishes a deferred decision, a mandate and a combined first contact', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route('**/security?*', async route => {
    const response = await route.fetch()
    const profile = await response.json()
    const base = { battles: [], escalation: [], decision: '', objective: '', counterpartObjective: '',
      towardPartner: -60, fromPartner: -40, modeled: true, warStartKnown: true }
    profile.relations = [
      { ...base, id: 'delay', partner: 'Italy', name: 'Deferred decision',
        politics: { pressure: 80, acute: true, timeline: [], responses: [],
          lastBlock: { on: '1999-12-29', reason: 'Assembly and supplies' } } },
      { ...base, id: 'mobilizing', partner: 'Poland', name: 'Mandate only', warSince: '1999-12-24' },
      { ...base, id: 'strikes', partner: 'Slovakia', name: 'Combined contact', warSince: '1999-12-21',
        firstContact: '1999-12-27', openingActions: 'Naval, Missile' },
    ]
    await route.fulfill({ response, json: profile })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Diplomacy')
  const relations = page.locator('.security-relation')
  const delay = relations.filter({ hasText: 'Deferred decision' })
  await delay.locator('summary').first().click()
  await expect(delay.getByText('Urgent crisis review')).toBeVisible()
  await expect(delay.getByText(/Assembly and supplies/)).toBeVisible()
  const pending = relations.filter({ hasText: 'Mandate only' })
  await expect(pending.locator('summary').first()).toContainText('Awaiting first contact')
  await expect(pending.getByText('First armed contact')).toHaveCount(0)
  const contact = relations.filter({ hasText: 'Combined contact' })
  await expect(contact.getByText('Military action authorized')).toBeVisible()
  await expect(contact.getByText('1999-12-21')).toBeVisible()
  await expect(contact.getByText('1999-12-27 · Naval · Missile')).toBeVisible()
})

test('trade partners on the map distinguish membership from the consultation stage', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route('**/security?*', async route => {
    if (!route.request().url().includes('view=diplomacy')) return route.continue()
    const response = await route.fetch()
    const profile = await response.json()
    profile.defensePacts.find(p => p.id === 'natoTreaty').review = {
      applications: [{ applicant: 'SVK', stage: 'Invited', opened: profile.date, reviewed: profile.date }],
      notices: [{ country: 'CZE', on: profile.date, months: 12 }],
      suspensions: [{ country: 'ITA', defender: 'DEU', since: profile.date }],
    }
    profile.agreements.push({
      id: 'consultation', name: 'AUT–CZE–DEU', member: false, members: [], suspended: [], former: false, cohesion: 68,
      fractureYears: 0, sessions: [{ stage: 'Consultation', motion: 'Founding', sponsor: 'AUT', parties: ['AUT', 'CZE', 'DEU'],
        reviewed: profile.date, opened: profile.date, votes: null }],
    })
    await route.fulfill({ response, json: profile })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Diplomacy')
  const panel = page.getByRole('region', { name: 'Trade and defense partners' })
  const pact = page.locator('.security-relation').filter({ hasText: 'Withdrawal announced' })
  await expect(pact.getByText('Notice period in months').locator('..')).toContainText('12')
  await expect(pact.getByText('Attack on an ally').locator('..')).toContainText('Germany')
  await expect(pact.getByText('Invitation', { exact: true })).toBeVisible()
  await expect(panel.getByText('New trade agreement')).toBeVisible()
  await expect(panel.getByText('No consent')).toHaveCount(0)
  await panel.getByText('CEFTA', { exact: true }).click()
  await expect(panel.getByText('Industrial tariff reduction').locator('..')).toContainText('90%')
  await expectNoDataSources(panel)
  const map = page.waitForResponse(response => response.url().includes('view=blocs'))
  await panel.getByRole('button', { name: 'Show partners on map' }).click()
  const data = await (await map).json()
  expect(data.economy).toContain('POL')
  expect(data.defense).toContain('POL')
  expect(data.defense).not.toContain('SVK')
  expect(data.economy).not.toContain('CZE')
  await expect(page.locator('.map-footer .legend').filter({ hasText: 'Both treaties' })).toBeVisible()
  await page.setViewportSize({ width: 350, height: 750 })
  await expect.poll(() => panel.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
})

test('linked conflicts distinguish fronts, support and signatures in diplomacy', async ({ page }) => {
  await useBasemapOnly(page)
  const conferenceId = 'c65cb263-ca9b-451f-9f75-5997ac972fe6'
  const first = { id: 'one', sideA: 'CZE', sideB: 'DEU', battleId: 'west', regionId: 'DE-BY', region: 'Bavaria' }
  const second = { id: 'two', sideA: 'POL', sideB: 'CZE', battleId: 'east', regionId: 'CZ-OL', region: 'Olomouc' }
  let command
  await page.route('**/security?*', async route => {
    const response = await route.fetch()
    const profile = await response.json()
    profile.network = {
      reviewed: profile.date,
      connections: [{ first, second, belligerents: ['CZE'], suppliers: ['FRA'], adjacent: false }],
      borders: [{ country: 'CZE', belligerent: 'POL', incidents: 2, pressure: 41, since: '2000-01-01', region: 'Olomouc', front: second }],
      missions: [{ donor: 'FRA', recipient: 'CZE', kits: 10, trainees: 25, delivered: true, departure: '2000-01-01', front: first }],
      conferences: [{ id: conferenceId, convenor: 'DEU', changed: '2000-01-01', parties: ['CZE', 'DEU', 'POL'],
        dispute: 'one', count: 2, signed: ['DEU', 'POL'], phase: 'Consulting', canVote: true }],
    }
    await route.fulfill({ response, json: profile })
  })
  await page.route('**/world-2000/commands', async route => {
    command = route.request().postDataJSON()
    await route.fulfill({ status: 409, json: { error: 'Conference closed' } })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Diplomacy')
  const panel = page.getByRole('region', { name: 'Linked conflicts' })
  await expect(panel).toBeVisible()
  await expect(panel).toContainText('2/3')
  await expect(panel.getByText('Fighting on both fronts').locator('..')).toContainText('Czechia')
  await expect(panel.getByText('Shared suppliers').locator('..')).toContainText('France')
  await expect(panel.getByText('Pressure').locator('..')).toContainText('41/100')
  await expect(panel.getByRole('button', { name: /Bavaria/ })).toHaveAttribute('data-battle', 'west')
  await panel.getByText('Military support missions').click()
  await expect(panel.getByText('Equipment kits').locator('..')).toContainText('10')
  await expectNoDataSources(panel)
  await page.setViewportSize({ width: 350, height: 750 })
  await expect.poll(() => panel.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
  await panel.getByRole('button', { name: 'Sign joint ceasefire' }).click()
  await expect.poll(() => command?.kind).toBe('conference-accept')
  expect(command.ceasefire).toMatchObject({ countryId: 'CZE', disputeId: 'one', offerId: conferenceId })
  await expect(panel.getByRole('alert')).toBeVisible()
})

test('a later ally can inspect both sides and dates of a joint war in diplomacy', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route('**/security?*', async route => {
    const response = await route.fetch()
    const profile = await response.json()
    profile.episodes = [{
      id: 'group', name: 'Coalition test', sideA: 'FJI', sideB: 'SVK', initiator: 'FJI', start: '1999-10-01',
      fronts: [], participants: ['CAN', 'CZE'], assistance: [{ countryId: 'POL', decision: 'Financial assistance' }],
      partners: [
        { countryId: 'AUS', ally: 'SVK', sponsor: 'SVK', jointDeclaration: false, on: '1999-11-15', basis: 'Test pact',
          leftOn: '1999-12-10', exitReason: 'Separate armistice' },
        { countryId: 'CAN', ally: 'FJI', sponsor: 'FJI', jointDeclaration: true, on: '1999-10-01', basis: 'Diplomatic agreement' },
        { countryId: 'CZE', ally: 'SVK', sponsor: 'SVK', jointDeclaration: false, on: '1999-11-30', basis: 'Test pact' },
      ],
    }]
    await route.fulfill({ response, json: profile })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Diplomacy')
  const wars = page.getByRole('region', { name: 'War coalitions' })
  await wars.locator('summary').first().click()
  await expect(wars.locator('summary').first()).toContainText('Slovakia +1')
  await expect(wars.getByText('Separate armistice')).toBeVisible()
  await wars.getByText('Assistance pledged').click()
  await expect(wars.getByText('Financial assistance')).toBeVisible()
  await expect(wars.getByRole('table')).toHaveCount(2)
  await expect(wars.getByRole('row').filter({ hasText: 'Canada' }).getByRole('cell')).toHaveText(['Joint declaration of war', '1999-10-01'])
  await expect(wars.getByRole('row').filter({ hasText: 'Czechia' }).getByRole('cell')).toHaveText(['Test pact', '1999-11-30'])
  await page.setViewportSize({ width: 390, height: 780 })
  await expect.poll(() => wars.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBe(true)
})

test('European integration stays within diplomacy and settled national budgets', async ({ page, request }) => {
  test.setTimeout(120_000)
  await useBasemapOnly(page)
  const world = '/api/v1/worlds/world-2000'
  const profile = async territory => (await request.get(world + '/profile', { params: { territory, date: '2000-01-01' } })).json()
  expect((await profile('CZE')).europe).toMatchObject({ stage: 'Negotiating', member: false, euro: false, funds: null })
  expect((await profile('FRA')).europe).toMatchObject({ member: true, schengen: true, euro: true, councilTotal: 87, parliamentTotal: 626 })
  expect((await profile('JPN')).europe).toBeNull()
  if ((await (await request.get(world + '?layers=0&overview=true')).json()).date === '2000-01-01') {
    expect((await postCommand(request, world, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await page.goto('/')
  const archive = page.getByLabel('Saved snapshot')
  await archive.selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('CZE')
  await chooseAdditionalSection(page, 'Diplomacy')
  const status = page.getByRole('region', { name: 'International status' })
  const organizations = status.getByRole('table', { name: 'International organizations' })
  await expect(organizations.getByRole('columnheader')).toHaveText(['Organization', 'Status', 'Since'])
  await expect(organizations.locator('svg, img')).toHaveCount(0)
  await expect(organizations.getByRole('row').filter({ hasText: 'United Nations' }).getByRole('cell'))
    .toHaveText(['Member', '1993-01-19'])
  const europe = organizations.getByRole('row').filter({ hasText: 'European Union' })
  await expect(europe.getByRole('cell')).toHaveText(['Accession negotiations', '—'])
  await europe.getByRole('button').click()
  await expect(organizations).toContainText('The country can receive pre-accession aid.')
  await expect(organizations).not.toContainText('Net EU transfers')
  await expect(status.getByText('Europe Agreement', { exact: true })).toBeVisible()
  await expect(status.getByText('Council votes', { exact: true })).toHaveCount(0)
  await country.selectOption('FRA')
  await chooseAdditionalSection(page, 'Diplomacy')
  await expect(europe).toContainText('Member state')
  await europe.getByRole('button').click()
  await expect(organizations).toContainText('trades duty-free within the EU')
  await expect(organizations).toContainText('shares monetary policy with the euro area')
  await organizations.getByRole('button', { name: 'United Nations', exact: true }).click()
  await expect(organizations).toContainText('permanent Security Council seat')
  await expect(status.getByText('10 / 87', { exact: true })).toBeVisible()
  await status.getByText('Current members · 15', { exact: true }).click()
  await expect(status.getByText(/Austria, Belgium/)).toBeVisible()
  await country.selectOption('JPN')
  await chooseAdditionalSection(page, 'Diplomacy')
  await expect(status.getByText('International organizations', { exact: true })).toBeVisible()
  await expect(status.getByText(/European Union/)).toHaveCount(0)
  await country.selectOption('CZE')
  await chooseAdditionalSection(page, 'Economy')
  await expect(page.getByText(/EU payments ·/)).toHaveCount(0)
  await page.getByRole('button', { name: 'Back to live' }).click()
  const budget = page.getByRole('region', { name: 'National budget accounts' })
  await budget.getByText(/EU payments ·/).click()
  await expect(budget.getByText('Net EU transfers', { exact: true })).toBeVisible()
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs', reduced: true })))
  await page.reload()
  await page.getByLabel('Uložený stav').selectOption('2000-01-01')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('CZE')
  const diplomacy = page.getByRole('button', { name: 'Diplomacie', exact: true })
  if (!await diplomacy.isVisible()) await page.getByLabel('Další sekce').click()
  await diplomacy.click()
  const orgs = page.getByRole('table', { name: 'Mezinárodní organizace' })
  await expect(orgs.locator('[data-organization="OECD"]')).toHaveCount(0)
  await expect(orgs.getByRole('columnheader')).toHaveText(['Organizace', 'Stav', 'Od'])
  await expect(orgs.getByRole('row').filter({ hasText: 'Evropská unie' })).toContainText('Přístupová jednání')
  await orgs.getByRole('button', { name: 'Evropská unie' }).click()
  await expect(page.getByText('Evropská dohoda', { exact: true })).toBeVisible()
  await expect(orgs).toContainText('Stát může čerpat předvstupní pomoc.')
  await orgs.getByRole('button', { name: 'Organizace spojených národů' }).click()
  await expect(orgs).toContainText('K tomuto datu nemá místo v Radě bezpečnosti OSN.')
  await orgs.getByRole('button', { name: 'Světová obchodní organizace' }).click()
  await expect(orgs).toContainText('konzultace k obchodnímu sporu')
  const nato = orgs.getByRole('button', { name: 'Severoatlantická aliance' })
  await nato.click()
  await expect(orgs).toContainText('požádat spojence o pomoc')
  await expect(orgs).toContainText('Váha v odhadu · 26')
  await expect(orgs).toContainText('Severoatlantická rada rozhoduje konsenzem.')
  await orgs.locator('[data-organization="IMF"]').click()
  await expect(orgs).toContainText('Přijetí programu sníží podporu vlády')
  await orgs.locator('[data-organization="IBRD"]').click()
  await expect(orgs).toContainText('patnáctileté rozvojové úvěry')
  await page.setViewportSize({ width: 390, height: 780 })
  await expect.poll(() => orgs.evaluate(el => el.scrollWidth <= el.parentElement.clientWidth + 1)).toBe(true)
  await nato.click()
  await expect(orgs).not.toContainText('požádat spojence o pomoc')
})

test('shows historical chip capacity only after the first international review', async ({ request, page }) => {
  test.setTimeout(120_000)
  const url = '/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-02-01')
  const profile = async (id, query = '') => {
    const response = await request.get(url + '/security?territory=' + id + query)
    expect(response.ok()).toBe(true)
    return (await response.json()).geopolitics.international
  }
  expect(await profile('USA', '&date=2000-01-01') == null).toBe(true)
  const usa = await profile('USA')
  const taiwan = await profile('TWN')
  expect(usa.date >= '2000-02-01').toBe(true)
  expect(taiwan.date).toBe(usa.date)
  expect(usa.chipShare).toBeGreaterThan(0)
  expect(taiwan.chipShare).toBeGreaterThan(0)
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('USA')
  await page.locator('.territory-navigation').getByRole('button', { name: 'Diplomacie' }).click()
  const panel = page.locator('.territory-body')
  await panel.getByText('Vliv a regionální napětí', { exact: false }).click()
  const share = panel.getByText('Podíl na světové výrobní kapacitě čipů', { exact: true })
  await expect(share).toBeVisible()
  await expect(share.locator('..')).toContainText(/\d+[\s,0-9]*%/)
})

test('membership effects use the selected government and settled month', async ({ page, request }) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  const url = '/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-02-01')
  await page.goto('/')
  const list = page.getByRole('table', { name: 'International organizations' })
  async function expand(country, id) {
    await page.getByRole('combobox', { name: 'Explore country' }).selectOption(country)
    await chooseAdditionalSection(page, 'Diplomacy')
    await list.locator('[data-organization="' + id + '"]').click()
    return list.locator('.membership-effects')
  }
  const eu = await expand('FRA', 'EU')
  await expect(eu).toContainText('Net EU transfers')
  await expect(eu).toContainText('Paid to the EU')
  await expect(await expand('SAU', 'OPEC')).toContainText('Actual production')
  await expect(await expand('THA', 'ASEAN')).toContainText('Industrial tariff reduction')
  await expect(list.locator('[data-organization="APEC"]')).toHaveCount(0)
  await expect(await expand('USA', 'IBRD')).toContainText('Loans provided')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await expect(await expand('CUB', 'OAS')).toContainText('Participation is restricted')
  await expect(list).not.toContainText('Weight in the estimate')
  await expect(await expand('NOR', 'EFTA')).toContainText('reduced by 20%')
  await expect(list).toContainText('Bloc cohesion')
  await expect(await expand('BRA', 'MERCOSUR')).toContainText('90% on industrial goods')
  await expect(await expand('TUV', 'UN')).toContainText('no vote until admitted')
  await expect(list).not.toContainText('has a vote on proposals')
})

test('selects Greenland within Denmark and shows the Cyprus areas under their sovereigns', async ({ page, request }) => {
  test.setTimeout(60_000)
  const labelsLoaded = page.waitForResponse(mapResponse('country-labels.geojson'), { timeout: 20_000 })
  await page.goto('/')
  const labels = await (await labelsLoaded).json()
  const denmark = labels.features.find(feature => feature.properties.id === 'DNK')
  expect(denmark.geometry.coordinates[0]).toBeGreaterThan(5)

  const countries = page.getByRole('combobox', { name: 'Explore country' })
  for (const id of ['GRL', 'WSB', 'ESB', 'CNM', 'ATA']) {
    await expect(countries.locator(':scope > option[value="' + id + '"]')).toHaveCount(0)
  }
  await page.getByRole('combobox', { name: 'Territory level' }).selectOption('country')
  const bounds = await page.getByLabel('Interactive political map').boundingBox()
  const greenland = projectWorldPoint([-42, 71], bounds)
  await expect.poll(async () => {
    await page.mouse.click(greenland.x, greenland.y)
    return page.getByRole('heading', { name: 'Denmark', exact: true }).isVisible()
  }).toBe(true)
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('GRL')
  await expect(page.getByRole('heading', { name: 'Greenland', exact: true })).toBeVisible()
  await expect(countries).toHaveValue('DNK')
  await expect(page.getByText('56,185', { exact: true })).toBeVisible()

  const { features } = await (await request.get('/maps/regions.geojson')).json()
  const owners = new Map(features.map(feature => [feature.properties.id, feature.properties.countryId]))
  expect(owners.get('GRL')).toBe('DNK')
  expect(owners.get('WSB')).toBe('GBR')
  expect(owners.get('ESB')).toBe('GBR')
  expect(owners.get('CNM')).toBe('CYP')
  const neutral = await (await request.get('/maps/neutral.geojson')).json()
  expect(neutral.features.some(feature => feature.properties.id === 'ATA')).toBe(true)
  expect(neutral.features.every(feature => !owners.has(feature.properties.id))).toBe(true)
})

test('shows compact regional choices in Slovenia and Latvia', async ({ page }) => {
  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  const regions = page.getByRole('combobox', { name: 'Explore region' })
  await countries.selectOption('SVN')
  await expect(regions.getByRole('option')).toHaveCount(7)
  await regions.selectOption('SI-CENTRAL')
  await expect(page.getByRole('heading', { name: 'Central Slovenia', exact: true })).toBeVisible()

  await countries.selectOption('LVA')
  await expect(regions.getByRole('option')).toHaveCount(7)
  await regions.selectOption('LV006')
  await expect(page.getByRole('heading', { name: 'Riga', exact: true })).toBeVisible()
})

test('keeps the clock, territory picker and map controls reachable at narrow widths', async ({ page }) => {
  test.setTimeout(60_000)
  await page.goto('/')
  const countries = page.getByLabel('Explore country')
  await expect(countries).toBeVisible()
  await expect(page.getByLabel('Simulation speed')).toBeVisible()
  for (const [width, height] of [[1440, 900], [1024, 768], [844, 390], [390, 780], [320, 640]]) {
    await page.setViewportSize({ width, height })
    await expect.poll(() => page.evaluate(() => {
      const fields = document.querySelectorAll('.top-controls :is(select, button), .map-toolbar > select, .segmented button, .map-layers summary')
      return [...fields].filter(field => {
        if (!field.clientWidth) return false
        const rect = field.getBoundingClientRect()
        return rect.left < 0 || rect.right > innerWidth || rect.bottom > innerHeight ||
          !field.contains(document.elementFromPoint(rect.x + rect.width / 2, rect.y + rect.height / 2))
      }).map(field => field.getAttribute('aria-label') ?? field.textContent)
    })).toEqual([])
  }
  const layers = page.locator('.map-layers summary')
  await layers.press('Space')
  await expect(page.getByLabel('Political names')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(layers).toBeFocused()
  await expect(page.getByRole('button', { name: 'Play', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Map settings', exact: true }).click()
  await page.getByLabel('Map indicator').selectOption('gdp')
  await expect(page.getByRole('button', { name: 'Political', exact: true })).toHaveAttribute('aria-pressed', 'true')
  await page.getByRole('button', { name: 'Combined', exact: true }).click()
  const opacity = page.getByRole('slider', { name: 'Overlay opacity' })
  await expect(opacity).toBeVisible()
  const slider = await opacity.boundingBox()
  const legend = await page.locator('.map-footer .legend').first().boundingBox()
  expect(slider.y + slider.height).toBeLessThanOrEqual(legend.y)
  await countries.selectOption('CZE')
  await page.getByRole('button', { name: 'Show on map' }).click()
  await expect(countries).toHaveValue('CZE')
  await page.locator('.sheet-summon').click()
  await expect(page.getByRole('heading', { name: 'Czechia', exact: true })).toBeVisible()
  await page.setViewportSize({ width: 844, height: 390 })
  await expect(page.getByRole('dialog', { name: 'Territory details' })).toBeVisible()
  await expect.poll(() => page.locator('.territory-body').evaluate(body => body.clientHeight)).toBeGreaterThan(150)
})

test('keeps the region explorer beside the map on desktop and fills the screen on mobile', async ({ page }) => {
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('/')
  const countries = page.getByRole('combobox', { name: 'Explore country' })
  await countries.selectOption('CZE')
  const sidebar = page.getByRole('complementary', { name: 'Territory details' })
  await expect(sidebar).toBeVisible()
  const trend = sidebar.locator('.overview-indicators .indicator-link')
  await expect(trend).toBeVisible()
  expect((await trend.boundingBox()).height).toBeGreaterThanOrEqual(24)
  expect((await sidebar.boundingBox()).width).toBeCloseTo(1440 * 0.4, 0)
  await sidebar.getByRole('combobox', { name: 'Explore region' }).selectOption('CZ-10')
  await expect(sidebar.getByRole('heading', { name: 'Prague', exact: true })).toBeVisible()

  await page.setViewportSize({ width: 390, height: 780 })
  const dialog = page.getByRole('dialog', { name: 'Territory details' })
  const close = dialog.getByRole('button', { name: 'Close details' })
  await expect(dialog).toBeVisible()
  expect(await dialog.boundingBox()).toMatchObject({ x: 0, y: 0, ...page.viewportSize() })
  await expect(close).toBeFocused()
  await expect(page.locator('.masthead')).toHaveJSProperty('inert', true)
  const disclosure = dialog.locator('.region-settlements > summary')
  await expect(disclosure).toBeVisible()
  expect((await disclosure.boundingBox()).height).toBeGreaterThanOrEqual(40)
  await page.setViewportSize({ width:740, height:346 })
  await expect(disclosure).toBeVisible()
  expect((await disclosure.boundingBox()).height).toBeGreaterThanOrEqual(40)
  await countries.focus()
  await expect(close).toBeFocused()
  const navigation = dialog.getByRole('group', { name: 'Territory view' })
  await page.setViewportSize({ width: 320, height: 780 })
  await expect.poll(() => navigation.evaluate(element => ({
    navigationFits: element.scrollWidth <= element.clientWidth,
    panelFits: element.closest('.inspector').scrollWidth <= element.closest('.inspector').clientWidth,
  }))).toEqual({ navigationFits: true, panelFits: true })
  const more = navigation.getByLabel('More sections')
  await more.focus()
  await more.press('Enter')
  await expect(navigation.getByRole('button', { name: 'Energy', exact: true })).toBeVisible()
  await more.press('Escape')
  await expect(navigation.getByRole('button', { name: 'Energy', exact: true })).toHaveCount(0)
  await expect(more).toBeFocused()
  await chooseAdditionalSection(dialog, 'Energy')
  await expect(dialog.getByLabel('Energy balance')).toBeVisible()
  await dialog.getByRole('combobox', { name: 'Explore region' }).selectOption('')
  await expect(dialog.getByRole('heading', { name: 'Czechia', exact: true })).toBeVisible()
  await close.click()
  await expect(dialog).toHaveCount(0)
  await expect(countries).toBeFocused()

  await countries.selectOption('LVA')
  await expect(dialog.getByRole('heading', { name: 'Latvia', exact: true })).toBeVisible()
  await expect(close).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await expect(countries).toBeFocused()
})

function polygonEdges(geometry) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  return polygons.flatMap(polygon => polygon.flatMap(ring => ring.slice(1).map((vertex, index) =>
    [vertex.join(','), ring[index].join(',')].sort().join('/'),
  )))
}

test('opens the historical conflict and defense accounts without leaking later battle history', async ({ page, request }) => {
  test.setTimeout(90_000)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const openingDiplomacy = await (await request.get('/api/v1/worlds/world-2000/security?territory=ETH&date=2000-01-01')).json()
  expect(openingDiplomacy.mediationChannels).toContainEqual(expect.objectContaining({
    channel: expect.objectContaining({ id: 'oau-framework', mediator: 'Organization of African Unity' }), active: true,
  }))
  expect(openingDiplomacy.relations).toContainEqual(expect.objectContaining({
    underwayAtOpening: true, firstContact: null,
  }))
  expect(openingDiplomacy.periodEvidence).toHaveLength(0)
  expect(openingDiplomacy.ceasefires.every(item => !item.canPropose)).toBe(true)
  const mapSnapshot = await (await request.get('/api/v1/worlds/world-2000?date=2000-01-01')).json()
  expect(mapSnapshot.battleMarkers.every(item => ['Active', 'Stalemate'].includes(item.status))).toBe(true)
  expect(mapSnapshot.battleMarkers.some(item => item.territory.id === 'SL-E')).toBe(false)
  const sierraLeone = await (await request.get('/api/v1/worlds/world-2000/security?territory=SLE&date=2000-01-01')).json()
  expect(sierraLeone.relations.flatMap(item => item.battles)).toContainEqual(expect.objectContaining({
    regionId: 'SL-E', status: 'Ceasefire',
  }))
  await page.getByRole('navigation', { name: 'Map preset' }).getByRole('button', { name: 'Conflicts' }).click()
  const grouped = page.locator('.battle-group').filter({ hasText: 'Huambo' }).first()
  await grouped.locator('summary').click()
  await expect(grouped.getByRole('button', { name: /Huambo/ })).toBeVisible()
  await expect(grouped.getByRole('button', { name: /Bié/ })).toBeVisible()
  await grouped.locator('summary').click()
  // The world view clusters nearby battles. Zoom in to inspect one front.
  await page.locator('.maplibregl-ctrl-zoom-in').click()
  const marker = page.getByRole('button', { name: /Battle in Tigray/ })
  await expect(marker).toBeVisible({ timeout: 30_000 })
  await expect(marker.locator('img')).toHaveJSProperty('naturalWidth', 72)
  expect((await marker.locator('img').boundingBox()).width).toBeLessThan(18)
  expect((await marker.boundingBox()).width).toBeGreaterThanOrEqual(24)
  await marker.click()
  const battle = page.getByRole('region', { name: 'Battle detail' })
  await expect(battle.getByRole('heading', { name: 'Tigray · Active' })).toBeVisible()
  await expect(battle.getByRole('table', { name: 'Battle history' })).toHaveCount(0)
  await expect(battle.getByRole('button', { name: 'Ethiopia', exact: true }).locator('use')).toHaveAttribute('href', /#flag-et-2000$/)
  await battle.getByRole('button', { name: 'Ethiopia', exact: true }).click()
  await expect(page.getByRole('heading', { name: 'Ethiopia', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Return to battle' }).click()
  await expect(page.getByLabel('Saved snapshot')).toHaveValue('2000-01-01')
  await expect(battle.getByRole('heading', { name: 'Tigray · Active' })).toBeVisible()
  await battle.getByRole('button', { name: 'Ethiopia', exact: true }).click()
  await chooseAdditionalSection(page, 'Diplomacy')
  await page.getByRole('searchbox', { name: 'Find a country' }).fill('ERI')
  await page.getByRole('region', { name: 'Diplomacy' }).getByRole('button', { name: /^Tigray · Active/ }).press('Enter')
  await expect(page.getByRole('heading', { name: 'Tigray', exact: true })).toBeVisible()
  await battle.getByText('Civilian impacts', { exact: true }).click()
  await expect(battle.getByText('Unknown / Unknown', { exact: true })).toBeVisible()
  await battle.getByRole('button', { name: 'Diplomacy' }).click()
  const diplomacyPanel = page.getByRole('region', { name: 'Diplomacy' })
  await expect(diplomacyPanel.getByRole('heading', { name: 'Ethiopia · Bilateral relations' })).toBeVisible()
  await expect(diplomacyPanel.getByRole('searchbox', { name: 'Find a country' })).toHaveValue('ERI')
  await expect(page.getByLabel('Explore region')).toHaveValue('')
  await chooseAdditionalSection(page, 'Military')
  await expect(page.getByRole('region', { name: 'Military' }).getByText('325,500', { exact: true })).toBeVisible()
  const ministry = page.getByRole('region', { name: 'Ministry of defense' })
  await ministry.getByText('Compare countries', { exact: true }).click()
  await ministry.getByLabel('Compare defense with').selectOption('CZE')
  await expect(ministry.getByRole('table', { name: 'Defense comparison' })).toContainText('CZE')
  await expect(ministry.getByText('War weariness', { exact: true })).toHaveCount(0)
  const budget = page.getByRole('region', { name: 'Military' }).locator('div')
    .filter({ has: page.getByText('Approved monthly budget', { exact: true }) })
  const world = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(world + '/security?territory=ETH&date=2000-01-01')).json()
  const number = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
  const amount = opening.defense.approvedMonthlyBudget
  const local = number.format(amount) + 'm ' + opening.currencyId
  await expect(budget.getByRole('definition')).toHaveText(local + ' (' + number.format(amount / opening.unitsPerDollar) + 'm USD)')
  const history = await request.get(world + '/battles/ethiopia-eritrea-border-ET-TI/history?date=2000-01-01')
  expect(history.ok()).toBe(true)
  expect(await history.json()).toEqual([])
  const congo = await (await request.get(world + '/battles?war=second-congo-war&date=2000-01-01')).json()
  expect(congo).toHaveLength(2)
  const coalition = await (await request.get(world + '/battles/second-congo-war-CD-EQ?date=2000-01-01')).json()
  expect(coalition.theatre).toHaveLength(2)
  expect(coalition.theatre.every(f => !f.on && !f.phase)).toBe(true)
  expect(coalition.theatre.every(f => !f.inCombat && f.sideACountryId === 'COD' && f.sideBCountryId === 'UGA')).toBe(true)
  expect(coalition.theatre.map(f => f.regionId)).toEqual(['CD-EQ', 'CD-NK'])
  expect(coalition.coalition.map(item => item.countryId)).toEqual(['ZWE', 'NAM'])
  const angola = await (await request.get(world + '/battles?war=angolan-civil-war&date=2000-01-01')).json()
  expect(angola.map(item => item.regionId)).toEqual(['AO-HUA', 'AO-BIE'])
  const huambo = await (await request.get(world + '/battles/angolan-civil-war-AO-HUA?date=2000-01-01')).json()
  expect(huambo.sideB).toContain('UNITA')
  expect(huambo.theatre.every(f => f.sideBCountryId === null && f.sideB === huambo.sideB)).toBe(true)
  expect(huambo.administrator).toBe('Angola')

  const live = await (await request.get(world)).json()
  if (live.date < '2000-02-01') {
    const advance = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(advance.ok()).toBe(true)
  }
  const early = await (await request.get(world + '/battles/ethiopia-eritrea-border-ET-TI?date=2000-01-03')).json()
  expect(early.battle.status).toBe('Active')
  expect(early.battle.outcome).toBeNull()
  expect(early.battle.latest.date).toBe('2000-01-03')
  expect(early.battle.latest.calculation.availability).toBe(0.82)
  const front = early.battle.latest.line
  expect(early.theatre.every(f => !f.on || f.on <= early.date)).toBe(true)
  expect(front.left.doctrine).toBeTruthy()
  expect(front.left.report.ammunition.map(m => m.class)).toEqual(['Infantry', 'Tank', 'Artillery', 'Rocket', 'Air'])
  for (const side of [front.left, front.right]) {
    expect(side.report.lots.every(l => l.ready >= 0 && l.transit >= 0 && l.reserve >= 0)).toBe(true)
    expect(side.report.units.every(u => u.days >= 0)).toBe(true)
  }
  expect(front.on).toBe('2000-01-03')
  expect(front.controlA + front.controlB + front.disputed).toBeCloseTo(1, 10)
  expect(front.sectors.length).toBeGreaterThanOrEqual(3)
  expect(front.left.engaged).toBeGreaterThan(0)
  expect(front.right.engaged).toBeGreaterThan(0)
  expect(mapSnapshot.battleMarkers.flatMap(m => m.battles).some(b => b.line)).toBe(false)
  expect(early.civilianEffects).toBeNull()
  const liveBattle = await (await request.get(world + '/battles/ethiopia-eritrea-border-ET-TI')).json()
  for (const detail of [early, liveBattle]) {
    const same = detail.theatre.find(item => item.id === detail.battle.id)
    expect(same.status).toBe(detail.battle.status)
    expect(same.score).toBe(detail.battle.score)
    expect(same.on ?? null).toBe(detail.battle.latest?.line?.on ?? null)
    expect(same.disputed ?? null).toBe(detail.battle.latest?.line?.disputed ?? null)
    expect(detail.theatre.every(item => !item.on || item.on <= detail.date)).toBe(true)
  }
  expect(liveBattle.civilianEffects.linkedBattles).toBeGreaterThan(0)
  expect(liveBattle.civilianEffects.deaths).toBeNull()
  const diplomacy = await (await request.get(world + '/security?territory=ETH')).json()
  expect(diplomacy.defense.service.weariness).toBeGreaterThan(0)
  expect(diplomacy.relations.find(item => item.id === 'ethiopia-eritrea-border').politics.timeline.length).toBeGreaterThan(0)
  expect(opening.defense.service).toBeUndefined()
  await page.getByLabel('Saved snapshot').selectOption('')
  await expect(ministry.getByText('War weariness', { exact: true })).toBeVisible()
  await ministry.getByText(/Personnel and spending/).click()
  await expect(ministry.getByRole('table', { name: 'Monthly defense ledger' })).toBeVisible()
  expect(diplomacy.proposals[0].votes).toHaveLength(15)
  expect(diplomacy.proposals[0].status).toBe('Adopted')
  const aid = diplomacy.foodAid.find(item => item.id === 'horn-border-staple-aid')
  expect(aid.deliveries[0].units).toBeGreaterThan(0)
  expect(aid.deliveries[0].units).toBeLessThan(aid.pledgedUnits)
  expect(aid.delivered).toBeCloseTo(aid.deliveries.reduce((sum, item) => sum + item.units, 0), 8)
  expect(aid.delivered).toBeLessThanOrEqual(aid.pledgedUnits)
  if (live.date >= '2000-03-01') expect(aid.status).toBe('Fulfilled')

  const register = page.getByRole('region', { name: 'Regional stationing and conflicts' })
  await register.getByText('Conflicts', { exact: true }).click()
  await register.locator('summary').filter({ hasText: /^ETH · ERI/ }).click()
  await register.getByRole('button', { name: /Tigray/ }).click()
  const day = battle.getByRole('slider', { name: /Review the battle/ })
  await expect(day).toBeVisible()
  const oldest = await battle.getByRole('table', { name: 'Battle history' }).getByRole('button').last().innerText()
  await day.press('Home')
  await expect(day).toHaveAttribute('aria-valuetext', oldest)
  await expect(battle.locator('.field-report h4')).toBeVisible()
  const equipment = battle.locator('.field-report .materiel').first()
  await equipment.getByText(/Equipment and reinforcements/).click()
  await expect(equipment.getByText('Days at current consumption')).toBeVisible()
  await expect(equipment).not.toContainText('NaN')
  await equipment.getByText(/Equipment losses/).click()
  await expect(equipment.locator('.bars')).toBeVisible()
  await equipment.getByText(/Equipment and reinforcements/).click()
  await battle.getByText('Forces and logistics', { exact: true }).click()
  await expect(battle.getByRole('rowheader', { name: 'Holding the line' })).toBeVisible()
  await expect(battle.getByRole('rowheader', { name: 'In direct combat' })).toBeVisible()
  const sectors = battle.getByRole('group', { name: 'Front sectors' }).getByRole('button')
  await sectors.first().click()
  await expect(battle.locator('.sector-info')).toContainText('Front sector 1')
  await sectors.first().click()
  await expect(battle.locator('.sector-info')).toHaveCount(0)
  await expect(battle.getByRole('row', { name: /Days cut off by land/ })).not.toContainText('NaN')
  await expect(battle.getByRole('row', { name: /Supplies delayed by congestion/ })).toBeVisible()
  await expect(battle.getByRole('row', { name: /Military doctrine/ })).toBeVisible()
  await expect(battle.getByRole('row', { name: /Transit days/ })).not.toContainText('NaN')
  await expect(battle.getByLabel('Fronts on date')).toHaveValue(oldest)
  await expect(battle.getByRole('button', { name: 'Play loaded reports' })).toBeVisible()
  const posture = battle.getByRole('row', { name: /Operational posture/ })
  await expect(posture).toBeVisible()
  await expect(posture.getByRole('cell')).toHaveCount(2)
  await expect(posture).toContainText(/Entrench|Conserve|Probe|Push forward|Break out/)
  await battle.getByRole('button', { name: 'Play loaded reports' }).click()
  await expect(battle.getByLabel('Fronts on date')).not.toHaveValue(oldest)
  await battle.getByRole('button', { name: 'Stop replay' }).click()
  await battle.getByLabel('Fronts on date').fill('2000-01-03')
  await expect(battle.locator('.field-report h4')).toContainText('2000-01-03')
  await expect(page.getByLabel('Saved snapshot')).toHaveValue('')
})

test('army badges rank totals by country before hiding competing regional badges', () => {
  const row = (countryId, id, personnel, service = 'Army') => ({ countryId, territory: { id }, personnel, service })
  const markers = [
    row('SVK', 'shared', 60), row('CZE', 'shared', 35), row('CZE', 'shared', 40),
    row('SVK', 'other', 24), row('AUT', 'other', 0),
    { ...row('AUT', 'shared', 500), approximateSite: true },
    { ...row('SVK', 'other', 500, 'Navy'), national: true },
  ]
  const totals = (items, scale) => armyBadges(items, scale).map(m => [m.countryId, m.personnel])
  for (const items of [markers, [...markers].reverse()]) {
    expect(totals(items, 'country')).toEqual([['SVK', 84], ['CZE', 75]])
    expect(totals(items, 'region')).toEqual([['CZE', 75], ['SVK', 24]])
    expect(totals(items, 'detail')).toEqual([['CZE', 75], ['SVK', 60], ['SVK', 24]])
    const summary = row('CZE', 'shared', 95, 'Summary')
    expect(totals([summary, ...items], 'country')).toEqual([['CZE', 95], ['SVK', 84]])
    expect(totals([...items, summary], 'country')).toEqual([['CZE', 95], ['SVK', 84]])
  }
})

test('army badges show one national total even for a selected country at world scale', async ({ page, request }) => {
  const world = '/api/v1/worlds/world-2000'
  const snapshot = await (await request.get(world + '?date=2000-01-01')).json()
  const rows = snapshot.militaryMarkers.filter(m => m.countryId === 'USA' && !m.approximateSite && !m.national && m.personnel > 0)
  expect(rows.length).toBeGreaterThan(1)
  const total = new Intl.NumberFormat('en').format(rows.reduce((sum, m) => sum + m.personnel, 0))

  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const selected = page.waitForResponse(response => response.ok() && new URL(response.url()).searchParams.get('territory') === 'USA')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
  await selected
  await expect(page.getByRole('heading', { name: 'United States of America', exact: true }).first()).toBeVisible()
  const badge = page.locator('.national-summary').filter({ has: page.locator('use[href$="#flag-us"]') })
  await expect(badge).toHaveAccessibleName(new RegExp(' · ' + total + ' personnel$'))
  await expect(badge.locator('use')).toHaveCount(1)
  await expect(page.locator('[data-army-region]')).toHaveCount(0)
})

test('army badges keep only the largest country total in a shared region at intermediate zoom', async ({ page }) => {
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=DEU/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const host = snapshot.militaryMarkers.find(m => m.countryId === 'DEU' && m.territory.id === 'DE-NW' && !m.national && !m.approximateSite)
    if (host) {
      const guest = { ...host, countryId: 'CZE', country: 'Czechia', flag: 'cz' }
      snapshot.militaryMarkers = [{ ...host, personnel: 6000 }, { ...guest, personnel: 3500 }, { ...guest, personnel: 4000 }]
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('DEU')
  await page.getByRole('button', { name: 'Show on map' }).click()
  const badge = page.locator('[data-army-region="DE-NW"]')
  await expect(badge).toHaveText('7.5k')
  await expect(badge).toHaveAccessibleName(/^Czechia · .+ · 7,500 personnel$/)
  await expect(badge.locator('use')).toHaveAttribute('href', /#flag-cz$/)
  // The selected territory can refresh while the badge is already visible.
  await page.unrouteAll({ behavior: 'wait' })
})

test('opens a regional army with a compact badge and reconciled personnel', async ({ page, request }) => {
  test.setTimeout(60_000)
  const world = '/api/v1/worlds/world-2000'
  const snapshot = await (await request.get(world + '?date=2000-01-01')).json()
  const markers = snapshot.militaryMarkers.filter(item => item.countryId === 'CZE' && item.personnel > 0)
  expect(new Set(markers.map(item => item.territory.id)).size).toBeGreaterThan(1)
  expect(markers.reduce((sum, item) => sum + item.personnel, 0)).toBe(59600)

  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Show on map' }).click()
  const anchor = [...markers].sort((a, b) => b.personnel - a.personnel)[0]
  const count = new Intl.NumberFormat('en').format(anchor.personnel)
  const marker = page.getByRole('button', { name: `Czechia · ${anchor.territory.name} · ${count} personnel` })
  await expect(marker).toHaveText(/^\d+(?:\.\d+)?k$/, { timeout: 25_000 })
  await expect(marker.locator('.unit-icon')).toBeVisible()
  await expect(marker.locator('use')).toHaveAttribute('href', /#flag-cz$/)
  const territoryPanel = page.getByRole('complementary', { name: 'Territory details' })
  await expect(territoryPanel.locator('.inspector-header time')).toHaveText('Snapshot · 1 January 2000')
  const territoryBounds = await territoryPanel.boundingBox()
  await marker.click()
  const armyPanel = page.getByRole('complementary', { name: 'Army · ' + anchor.territory.name })
  await expect(armyPanel).toBeVisible()
  await expect(armyPanel.locator('.inspector-header time')).toHaveText('1 January 2000')
  expect(await armyPanel.boundingBox()).toEqual(territoryBounds)
  await expect(territoryPanel).toHaveCount(0)
  const army = armyPanel.getByRole('region', { name: 'Regional army' })
  await expect(army.getByRole('heading', { name: 'Czechia', exact: true })).toBeVisible()
  await expect(army.locator('.force-total dd')).toHaveText(count)
  await expect(army.getByRole('table', { name: 'Formation roster' }).getByRole('columnheader'))
    .toHaveText(['Service', 'Status', 'Personnel'])
  await army.getByText('Personnel by service', { exact: true }).click()
  await expect(army.getByRole('table', { name: 'Types of units' }).getByText('Ground forces')).toBeVisible()
  await expect(army.getByRole('columnheader', { name: 'Unit types', exact: true })).toBeVisible()
  await expect(army.getByText(/World Bank|estimate|modeled/i)).toHaveCount(0)
  const detail = await (await request.get(world + '/armies/CZE/' + anchor.territory.id + '?date=2000-01-01')).json()
  expect(detail.units.reduce((sum, item) => sum + item.personnel, 0)).toBe(anchor.personnel)
  await page.setViewportSize({ width: 390, height: 780 })
  const mobileArmy = page.getByRole('dialog', { name: 'Army · ' + anchor.territory.name })
  await expect(mobileArmy).toBeVisible()
  expect(await mobileArmy.boundingBox()).toMatchObject({ x: 0, y: 0, ...page.viewportSize() })
  await expect.poll(() => mobileArmy.locator('.inspector-body').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  const close = mobileArmy.getByRole('button', { name: 'Close army panel' })
  await expect(close).toBeFocused()
  await expect(page.locator('.atlas')).toHaveJSProperty('inert', true)
  await close.click()
  const mobileTerritory = page.getByRole('dialog', { name: 'Territory details' })
  await expect(mobileTerritory.getByRole('heading', { name: 'Czechia', exact: true })).toBeVisible()
  await expect(mobileTerritory.getByRole('button', { name: 'Close details' })).toBeFocused()
})

test('map markers leave space for Indian place names and rotated labels across the date line', () => {
  const label = (id, coordinates, properties) => ({ layer: { id }, geometry: { type: 'Point', coordinates }, properties })
  const view = {
    getZoom: () => 4, getBearing: () => 0, getCenter: () => ({ lng: 90 }),
    project: ([x, y]) => ({ x: (x - 80) * 23, y: (24 - y) * 23 }),
    queryRenderedFeatures: ({ layers }) => [
      label('country-labels', [80, 24], { text: 'Indie', size: 4.3, angle: 0 }),
      label('places', [73, 19], { name: 'Mumbai' }),
      label('region-labels', [78, 12], { text: 'Tamil\nNadu', size: 1, angle: 0 }),
      label('region-labels', [-179, 24], { text: 'Example', size: 2, angle: 90 }),
    ].filter(f => layers.includes(f.layer.id)),
  }
  const covers = visibleNames(view, name => name)
  expect(covers(0, 0, 42, 9)).toBe(true)
  expect(covers(0, 45, 42, 9)).toBe(false)
  expect(covers(-161, 115, 10, 9)).toBe(true)
  expect(covers(-126, 115, 10, 9)).toBe(true)
  expect(covers(-46, 299, 10, 9)).toBe(true)
  expect(covers(101 * 23, 70, 10, 9)).toBe(true)
  expect(covers(101 * 23 + 70, 0, 10, 9)).toBe(false)
})

test('overview ranks passenger and freight hubs separately and bounds activity sizes', () => {
  const capacity = (id, mode, passengers, food = 0, energy = 0) =>
    ({ id, mode, monthlyCapacity: { passengers, food, energy } })
  const ranks = terminalRanks([
    capacity('small', 'airport', 100), capacity('large', 'airport', 3000),
    capacity('ferry', 'port', 10), capacity('cargo', 'port', 0, 3),
    capacity('energy', 'port', 0, 0, 2), capacity('unused', 'port', 0),
  ])
  expect([...ranks].filter(([, rank]) => rank < hubLimit(0)).map(([id]) => id).sort())
    .toEqual(['cargo', 'energy', 'ferry', 'large'])
  expect(ranks.has('unused')).toBe(false)
  const historical = siteRanks([
    { id: 'rail' }, { id: 'air', traffic: { passengers: 1500 } },
    { id: 'box', containerThroughput: { containerTeu: 300 } },
    { id: 'bulk', cargoThroughput: { cargoTonnes: 500 } },
  ])
  expect([...historical.keys()].sort()).toEqual(['air', 'box', 'bulk'])
  expect([0, 1, 2, 3, 4].map(hubLimit)).toEqual([1, 3, 8, 24, 64])
  expect([0, 2, 4, 8, 13].map(activitySize)).toEqual([14, 17, 22, 28, 28])
})

test('fixed map sites share the layer key artwork and keep transparent hit areas', async ({ page }) => {
  await page.goto('/')
  const layers = page.locator('.map-layers')
  await layers.locator('summary').click()
  const keys = layers.locator('.site-key img')
  await expect(keys).toHaveCount(9)
  const artwork = await keys.evaluateAll(images => images.map(image => image.src))
  expect(new Set(artwork).size).toBe(9)
  await layers.getByRole('button', { name: 'Zoom in', exact: true }).click()
  const marker = page.locator('button.military-site').first()
  await expect(marker).toBeVisible({ timeout: 15_000 })
  expect(artwork).toContain(await marker.locator('img').first().getAttribute('src'))
  await expect(marker).toHaveCSS('background-color', 'rgba(0, 0, 0, 0)')
  await expect(marker).toHaveCSS('border-width', '0px')
  await expect(marker).toHaveCSS('min-height', '24px')
  const icon = marker.locator('img').first()
  const initialSize = await icon.evaluate(img => img.width)
  expect(initialSize).toBeLessThan(24)
  await marker.press('Shift+Tab')
  await page.keyboard.press('Tab')
  await expect(marker).toBeFocused()
  await expect(marker).toHaveCSS('outline-style', 'solid')
  // Zoom around this base. Zooming around the map centre can take every
  // site out of view, and collision placement can reorder the buttons.
  const name = await marker.getAttribute('aria-label')
  const sameSite = page.getByRole('button', { name, exact: true })
  await sameSite.hover()
  await page.mouse.wheel(0, -900)
  await expect.poll(() => sameSite.locator('img').first().evaluate(img => img.width)).toBeGreaterThan(initialSize)
  await expect(sameSite).toBeInViewport({ ratio: 1 })
})

test('map overlay presets preserve the indicator and the chosen visibility', async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('worldsim.showTrade', 'true'))
  await page.goto('/')
  await page.getByLabel('Map indicator').selectOption('gdp')
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await expect(page.getByRole('checkbox', { name: 'Energy links' })).toHaveCount(0)
  await expect(page.locator('.trade-marker[title*="energy units"]')).toHaveCount(0)
  await page.getByRole('button', { name: 'Armies', exact: true }).click()
  await expect(page.getByRole('checkbox', { name: 'Military', exact: true })).toBeChecked()
  await expect(page.getByRole('checkbox', { name: 'Civil terminals' })).not.toBeChecked()
  await expect(page.getByLabel('Map indicator')).toHaveValue('gdp')
  await page.reload()
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await expect(page.getByRole('checkbox', { name: 'Military', exact: true })).toBeChecked()
  await expect(page.getByRole('checkbox', { name: 'Civil terminals' })).not.toBeChecked()
  await page.getByRole('button', { name: 'Transport hubs', exact: true }).click()
  await expect(page.getByRole('checkbox', { name: 'Civil terminals' })).toBeChecked()
  await expect(page.getByRole('checkbox', { name: 'Infrastructure', exact: true })).toBeChecked()
  await expect(page.locator('.trade-marker[title*="energy units"]')).toHaveCount(0)
  await page.reload()
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await expect(page.getByRole('checkbox', { name: 'Infrastructure', exact: true })).toBeChecked()
  await expect(page.getByRole('combobox', { name: 'Find infrastructure' })).toBeVisible()
})

function containsPoint(geometry, [x, y]) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  const inside = ring => {
    let contained = false
    for (let index = 1; index < ring.length; index++) {
      const [x0, y0] = ring[index - 1]
      const [x1, y1] = ring[index]
      if ((y0 > y) !== (y1 > y) && x < x0 + (y - y0) * (x1 - x0) / (y1 - y0)) contained = !contained
    }
    return contained
  }
  return polygons.some(([outer, ...holes]) => inside(outer) && !holes.some(inside))
}

test('shows independent legislative and presidential schedules in country profiles', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  const field = name => page.locator('dl > div').filter({ has: page.getByText(name, { exact: true }) }).getByRole('definition')

  await country.selectOption('USA')
  await openMandates(page)
  await expect(field('President')).toHaveText('Democratic Party')
  await expect(field('House of Representatives term')).toHaveText('2 years')
  await expect(field('Presidential term')).toHaveText('4 years')
  await expect(field('Next legislative election')).toHaveText('7 November 2000')
  await expect(field('Next presidential election')).toHaveText('7 November 2000')

  await country.selectOption('MEX')
  await openMandates(page)
  await expect(field('President')).toHaveText('Institutional Revolutionary Party')
  await expect(field('Presidential term')).toHaveText('6 years')
  await expect(field('Term started')).toHaveText('1 December 1994')
  await expect(field('Next presidential election')).toHaveText('2 July 2000')

  await country.selectOption('BRA')
  await openMandates(page)
  await expect(field('President')).toHaveText('Brazilian Social Democratic Party')
  await expect(field('Next presidential election')).toHaveText('6 October 2002')

  await country.selectOption('FRA')
  await openMandates(page)
  await expect(field('President')).toHaveText('Rally for the Republic')
  await expect(field('Presidential term')).toHaveText('7 years')
  await expect(field('Next presidential election')).toHaveText('21 April 2002')
  await expect(field('Next presidential term')).toHaveCount(0)

  await country.selectOption('ROU')
  await openMandates(page)
  await expect(field('President')).toHaveText('Democratic Convention of Romania')
  await expect(field('Presidential term')).toHaveText('4 years')
  await expect(field('Next presidential election')).toHaveText('26 November 2000')

  await country.selectOption('RUS')
  await openMandates(page)
  await expect(field('Political regime')).toHaveText('Electoral autocracy')
  await expect(field('Acting president')).toHaveText('Independent (national-conservative)')
  await expect(field('Next presidential election')).toHaveText('26 March 2000')
  await expect(field('Next legislative election')).toHaveText('21 December 2003')

  await country.selectOption('CHN')
  await expect(field('President')).toHaveText('Communist Party of China')
  await expect(page.getByText('Elections and mandates', { exact: true })).toHaveCount(0)
  await page.getByText("National People's Congress seats", { exact: true }).click()
  await expect(page.getByRole('table', { name: 'Seat allocation' }).getByRole('row', { name: /Communist Party of China 2130/ })).toBeVisible()
  await expect(field('Next legislative election')).toHaveCount(0)
  await expect(page.getByRole('link', { name: /election law|source/i })).toHaveCount(0)
})


test('shows parliamentary leaders and governing parties at the opening date', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  const field = name => page.locator('dl > div').filter({ has: page.getByText(name, { exact: true }) }).getByRole('definition')

  await country.selectOption('CZE')
  await expect(field('Prime Minister')).toContainText('Czech Social Democratic Party')
  await expect(field('President')).toContainText('Independent (liberal)')
  await expect(field('President').locator('time')).toHaveAttribute('datetime', '1998-02-02')
  await expect(field('Governing parties')).toHaveText('Czech Social Democratic Party')
  await page.locator('summary').filter({ hasText: 'Chamber of Deputies seats' }).click()
  const seats = page.getByRole('table', { name: 'Seat allocation' })
  await expect(seats.getByRole('row', { name: /Czech Social Democratic Party Government 74/ })).toBeVisible()
  await expect(page.getByText('200 seats · 101 for a majority', { exact: true })).toBeVisible()

  await country.selectOption('DEU')
  await expect(field('Federal Chancellor')).toContainText('Social Democratic Party of Germany')
  await expect(field('Federal President')).toContainText('Social Democratic Party of Germany')
  await expect(field('Governing parties')).toHaveText('Social Democratic Party of Germany, Alliance 90/Greens')
  const bundestag = page.locator('details').filter({ has: page.locator('summary').getByText('Bundestag seats', { exact: true }) })
  await expandSection(bundestag)
  await expect(seats.getByRole('row', { name: /Social Democratic Party of Germany Government 298/ })).toBeVisible()
  await expect(seats.getByRole('row', { name: /Alliance 90\/Greens Government 47/ })).toBeVisible()
  await expect(bundestag.getByText('Extra seats for this term 13', { exact: true })).toBeVisible()

  await country.selectOption('GBR')
  await openMandates(page)
  await expect(field('Prime Minister')).toContainText('Labour Party')
  await expect(field('Monarch')).toContainText('Independent (nonpartisan)')
  await expect(field('House of Commons term')).toHaveText('Up to 5 years')
  await expect(field('Regular legislative election')).toHaveText('2 May 2002')

  await country.selectOption('SWE')
  await openMandates(page)
  await expect(field('Prime Minister')).toContainText('Social Democratic Party')
  await expect(field('Monarch')).toContainText('Independent (nonpartisan)')
  await expect(field('Riksdag term')).toHaveText('4 years')
  await expect(field('Next legislative election')).toHaveText('15 September 2002')
})


test('keeps district and list votes distinct on a narrow regional panel', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=DE-BY/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const state = snapshot.countries.find(c => c.id === 'DEU')
    const region = state.regions.find(r => r.id === 'DE-BY')
    region.ballot = {
      eligible: 3300000, turnout: 3000000,
      allocation: 'The regional list fills the gap between each party’s entitlement and its district seats.',
      groups: [
        { affiliation: 'Social Democratic Party of Germany', votes: 1345678, listVotes: 1478901, seats: 17, listSeats: 24 },
        { affiliation: 'CDU/CSU', votes: 1654322, listVotes: 1521099, seats: 27, listSeats: 15 },
      ],
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByLabel('Explore country').selectOption('DEU')
  await page.getByLabel('Explore region').selectOption('DE-BY')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const table = page.getByRole('table', { name: 'Regional vote totals' })
  const party = table.locator('tbody').filter({ hasText: 'Social Democratic Party of Germany' })
  await expect(party.getByRole('row', { name: /Candidate votes 1.345.678 17/ })).toBeVisible()
  await expect(party.getByRole('row', { name: /List votes 1.478.901 24/ })).toBeVisible()
  await page.setViewportSize({ width: 360, height: 800 })
  await expect(table).toBeVisible()
  await expect.poll(() => table.evaluate(node => node.getBoundingClientRect().width <= node.parentElement.clientWidth + 1)).toBe(true)
  await expectNoDataSources(table)
})

test('names the shared district without assigning its seats twice', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=KR-50/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const state = snapshot.countries.find(c => c.id === 'KOR')
    const region = state.regions.find(r => r.id === 'KR-50')
    region.ballot = {
      eligible: 48000, turnout: 30000, districtRegion: 'KR-44',
      allocation: 'One vote elects local candidates and counts towards party seats nationally.',
      groups: [{ affiliation: 'Independent', votes: 30000, seats: null }],
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByLabel('Explore country').selectOption('KOR')
  await page.getByLabel('Explore region').selectOption('KR-50')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const details = page.locator('details.assembly').filter({ hasText: 'Regional ballots' })
  await expect(details.getByText('District seats counted with')).toBeVisible()
  await expect(details).toContainText('South Chungcheong')
  await expect(details.getByRole('row', { name: /Independent 30.000 —/ })).toBeVisible()
  await page.setViewportSize({ width: 320, height: 800 })
  await expect.poll(() => details.evaluate(node => node.scrollWidth <= node.clientWidth + 1)).toBe(true)
  await expectNoDataSources(details)
})

test('shows the Dublin district sizes with regional first preferences', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=IRL-5574/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const state = snapshot.countries.find(c => c.id === 'IRL')
    const region = state.regions.find(r => r.id === 'IRL-5574')
    region.ballot = {
      eligible: 760000, turnout: 515000, districtSizes: [4, 3, 4, 4, 3, 3, 5, 5, 4, 4, 3, 5],
      allocation: 'First preferences are shown here. Each district transfers surplus votes and preferences from eliminated candidates.',
      groups: [{ affiliation: 'Independent', votes: 48000, seats: 4 }],
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByLabel('Explore country').selectOption('IRL')
  const region = page.getByLabel('Explore region')
  await region.selectOption('IRL-5574')
  await expect(region.locator('option:checked')).toContainText('Dublin')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const details = page.locator('details.assembly').filter({ hasText: 'Regional ballots' })
  await expect(details.getByText('Seats in each district')).toBeVisible()
  await expect(details).toContainText('4 · 3 · 4 · 4 · 3 · 3 · 5 · 5 · 4 · 4 · 3 · 5')
  await page.setViewportSize({ width: 320, height: 800 })
  await expect.poll(() => details.evaluate(node => node.scrollWidth <= node.clientWidth + 1)).toBe(true)
  await expectNoDataSources(details)
})

test('keeps the legal majority while district seats await a supplementary election', async ({ page }) => {
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  for (const [id, free, width] of [['RUS', '9', 360], ['UKR', '4', 320]]) {
    await page.getByLabel('Explore country').selectOption(id)
    const chamber = page.locator('details.assembly').filter({ hasText: 'Next supplementary election' })
    await expect(chamber.locator('summary')).toBeVisible()
    if (!await chamber.evaluate(node => node.open)) await chamber.locator('summary').click()
    await expect(chamber).toContainText('450 seats · 226 for a majority')
    await expect(chamber.locator('div').filter({ has: page.getByText('District seats to fill', { exact: true }) }).locator('dd')).toHaveText(free)
    await expect(chamber.getByRole('row').filter({ hasText: 'Vacant seats' }).getByRole('cell')).toHaveText(free)
    await expect(chamber.getByText('Last supplementary election')).toHaveCount(0)
    await page.setViewportSize({ width, height: 800 })
    await expect.poll(() => chamber.evaluate(node => node.scrollWidth <= node.clientWidth + 1)).toBe(true)
    await expectNoDataSources(chamber)
    await page.setViewportSize({ width: 1280, height: 800 })
  }
})

test('shows confidence support separately from government seats', async ({ page }) => {
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('NZL')
  const chamber = page.locator('details.assembly').filter({ hasText: 'House of Representatives seats' })
  await chamber.locator('summary').click()
  await expect(chamber.getByText('Government seats 59', { exact: true })).toBeVisible()
  await expect(chamber.getByText('Government and support seats 66', { exact: true })).toBeVisible()
  const greens = chamber.getByRole('row').filter({ hasText: 'Green Party of Aotearoa' })
  await expect(greens.getByText('Confidence support', { exact: true })).toBeVisible()
  await expect(greens.getByText('Government', { exact: true })).toHaveCount(0)

  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  const deputies = page.locator('details.assembly').filter({ hasText: 'Chamber of Deputies seats' })
  await deputies.locator('summary').click()
  await expect(deputies.getByText('Government seats 74', { exact: true })).toBeVisible()
  await expect(deputies.getByText('Seats pledged to abstain on confidence 63', { exact: true })).toBeVisible()
  await expect(deputies.getByText(/Government and support seats/)).toHaveCount(0)
  const opposition = deputies.getByRole('row').filter({ hasText: 'Civic Democratic Party' })
  await expect(opposition.getByText('Tolerance agreement', { exact: true })).toBeVisible()
  await expect(opposition.getByText('Confidence support', { exact: true })).toHaveCount(0)
})

test('distinguishes an open runoff, an incoming mandate and a confirmation vote', async ({ page, request }) => {
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  const panel = page.locator('.government-overview')
  const field = name => panel.locator('dl > div').filter({ has: page.getByText(name, { exact: true }) }).getByRole('definition')
  await country.selectOption('CHL')
  await openMandates(panel)
  await expect(field('Presidential runoff')).toHaveText('16 January 2000')
  await expect(field('President-elect')).toHaveCount(0)
  await panel.getByText('Presidential ballot', { exact: true }).click()
  await expect(panel.getByText('First-round result', { exact: false })).toContainText('12 December 1999')
  await expect(panel.getByText('Coalition of Parties for Democracy', { exact: true }).last().locator('..')).toContainText('47.95%')
  await expect(panel.locator('li').filter({ hasText: 'Alliance for Chile' }).last()).toContainText('47.51%')
  await country.selectOption('GTM')
  await openMandates(panel)
  await expect(field('President-elect')).toHaveText('Guatemalan Republican Front')
  await expect(field('Upcoming inauguration')).toHaveText('14 January 2000')
  await expect(field('Presidential runoff')).toHaveCount(0)
  const response = await request.get('/api/v1/worlds/world-2000?date=2000-01-01&territory=GTM')
  const { countries } = await response.json()
  const executive = countries.find(item => item.id === 'GTM').executive
  expect(executive.presidentElect).toEqual({ affiliation: 'Guatemalan Republican Front' })
  expect(JSON.stringify(executive)).not.toMatch(/mandate\/|office\/|Portillo|Arzú/)
  await country.selectOption('EGY')
  await openMandates(panel)
  await expect(field('Next confirmation vote')).toBeVisible()
  await expect(field('Presidential voting system')).toHaveText('Nomination confirmed by referendum')
  await country.selectOption('ARG')
  await openMandates(panel)
  await expect(field('First-round requirement')).toContainText('> 45 % or ≥ 40 % with a lead over 10 pp')
})

test('shows ballot affiliations for the selected year without personal names', async ({ page, request }) => {
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  const field = name => page.locator('dl > div').filter({ has: page.getByText(name, { exact: true }) }).getByRole('definition')

  await country.selectOption('CAN')
  await openMandates(page)
  await expect(field('House of Commons term')).toHaveText('Up to 5 years')
  await expect(field('Regular legislative election')).toHaveText('27 May 2002')

  await country.selectOption('USA')
  await page.getByText('Presidential ballot', { exact: true }).click()
  const ballot = page.locator('details').filter({ has: page.getByText('Presidential ballot', { exact: true }) })
  await expect(ballot.getByText('Democratic Party', { exact: true })).toBeVisible()
  await expect(ballot.getByText('Republican Party', { exact: true })).toBeVisible()
  await expect(ballot.getByText('Green Party', { exact: true })).toBeVisible()
  await expect(page.getByText('George W. Bush', { exact: true })).toHaveCount(0)

  const response = await request.get('/api/v1/worlds/world-2000?date=2000-01-01&territory=USA')
  expect(response.ok()).toBe(true)
  const { countries } = await response.json()
  const { executive } = countries.find(item => item.id === 'USA')
  expect(executive.candidates).toContainEqual({ affiliation: 'Republican Party' })
  expect(JSON.stringify(executive)).not.toMatch(/Bill Clinton|George W\. Bush|Al Gore/)

  await country.selectOption('RUS')
  if (await ballot.getAttribute('open') === null) await page.getByText('Presidential ballot', { exact: true }).click()
  await expect(ballot.getByText('Independent (national-conservative)', { exact: true })).toBeVisible()
  await expect(ballot.getByText('Currently eligible groups')).toBeVisible()
  await expect(ballot.getByText('Independent (liberal)', { exact: true })).toHaveCount(0)

  await country.selectOption('FIN')
  if (await ballot.getAttribute('open') === null) await page.getByText('Presidential ballot', { exact: true }).click()
  await expect(ballot.getByText('Registered nominations')).toBeVisible()
  await expect(ballot.locator('li')).toHaveCount(7)
  await expect(ballot).not.toContainText(/Halonen|Ahtisaari|Aho |%/i)

  await country.selectOption('CZE')
  const legislature = page.locator('details').filter({ has: page.getByText('Legislative ballot', { exact: true }) })
  await legislature.locator('summary').click()
  await expect(legislature.getByText('Civic Democratic Party', { exact: true })).toBeVisible()
  await expect(page.getByText('Václav Klaus', { exact: true })).toHaveCount(0)
})

test('separates nonresident votes and reserved seats from domestic figures', async ({ page, request }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const response = await request.get(world + '?territory=HRV&layers=0')
  expect(response.ok()).toBe(true)
  const { assembly } = (await response.json()).countries.find(c => c.id === 'HRV')
  const tally = assembly.nonresident
  expect(tally).toMatchObject({ reserved: 5, byTurnout: true })
  expect(tally.registered).toBeGreaterThan(tally.votes)
  expect(tally.seats).toBeGreaterThan(0)
  expect(assembly.seats).toBe(145 + tally.seats)
  await useBasemapOnly(page)
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('HRV')
  const body = page.locator('details.assembly').filter({ has: page.getByText('Votes from abroad', { exact: true }) })
  await body.locator('summary').first().press('Enter')
  const value = label => body.locator('dl > div').filter({ has: page.getByText(label, { exact: true }) }).getByRole('definition')
  await expect(value('Registered abroad')).toHaveText(tally.registered.toLocaleString('en-US'))
  await expect(value('Votes from abroad')).toHaveText(tally.votes.toLocaleString('en-US'))
  await expect(value('External seats by turnout')).toHaveText(String(tally.seats))
  for (const width of [360, 320]) {
    await page.setViewportSize({ width, height: 800 })
    await expect(value('Reserved minority seats')).toBeVisible()
    await expect(value('Reserved minority seats')).toHaveText('5')
    await expect.poll(() => body.evaluate(el => {
      const boxes = [el, ...el.querySelectorAll('table, th, td, dt, dd, p')]
      return Math.max(...boxes.map(box => box.scrollWidth - box.clientWidth))
    })).toBeLessThanOrEqual(1)
  }
  await page.setViewportSize({ width: 1280, height: 900 })
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await expect(page.getByText('Votes from abroad', { exact: true })).toHaveCount(0)
})

test('keeps unscheduled future parliaments out of the archive and the live world', async ({ page, request }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await useBasemapOnly(page)
  await page.goto('/')
  const archive = page.getByLabel('Saved snapshot')
  await archive.selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  for (const [id, title, opening] of [
    ['PAK', 'National Assembly', '16 November 2002'],
    ['SOM', 'Transitional National Assembly', '13 August 2000'],
  ]) {
    await country.selectOption(id)
    await expect(country).toHaveValue(id)
    const snapshot = await (await request.get(world + '?date=2000-01-01&territory=' + id)).json()
    const polity = snapshot.countries.find(item => item.id === id)
    expect(polity.assemblyOpening ?? null).toBeNull()
    expect(polity.assembly ?? null).toBeNull()
    await expect(page.getByText(title + ' convenes', { exact: true })).toHaveCount(0)
    await expect(page.getByText(opening, { exact: true })).toHaveCount(0)
    await expect(page.getByText(title + ' seats', { exact: true })).toHaveCount(0)
    await expect(page.getByText('Next legislative election', { exact: true })).toHaveCount(0)
  }

  await advanceUntil(request, world, '2000-09-01')
  const live = await (await request.get(world + '?territory=SOM')).json()
  const host = live.countries.find(item => item.id === 'SOM')
  expect(host.assemblyOpening ?? null).toBeNull()
  expect(host.assembly?.formed).not.toBe('2000-08-13')
  await page.getByRole('button', { name: 'Back to live' }).click()
  await expect(page.getByText('Transitional National Assembly convenes', { exact: true })).toHaveCount(0)
  const eventUrl = world + '/event?eventId=' + encodeURIComponent('2000-08-13/legislature_convened/SOM')
  expect((await request.get(eventUrl + '&date=2000-01-01')).status()).toBe(404)
  expect((await request.get(eventUrl)).status()).toBe(404)
  expect((await request.get(world + '?territory=CZ-10/invalid-level')).status()).toBe(404)
})

test('matches crisis pressure in the rankings and in the national review', async ({ request, page }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const snapshot = await (await request.get(world + '?territory=CZE')).json()
  const affairs = snapshot.countries.find(c => c.id === 'CZE').progress.review.affairs
  const current = affairs.history.at(-1)
  const ranks = await (await request.get(world + '/rankings')).json()
  const row = ranks.rows.find(c => c.id === 'CZE')
  expect(row.crisisPressure).toBeCloseTo(current.score, 6)
  expect(row.pressureKind).toBe(current.kind)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Development')
  const panel = page.locator('.review .pressures')
  await panel.locator(':scope > summary').click()
  const factors = panel.locator('details[open] meter')
  await expect(factors).toHaveCount(current.factors.length)
  expect(await factors.evaluateAll(nodes => nodes.map(n => n.value))).toEqual(current.factors.map(f => f.points))
  await page.locator('.review summary').filter({ hasText: 'National priorities' }).click()
  await expect(page.locator('.review').getByText('Diplomatic credibility', { exact: false })).toBeVisible()
  await expectNoDataSources(panel)
})

test('compares political practice with law without imposing a scheduled reform', async ({ page, request }) => {
  test.setTimeout(180_000)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const chooser = page.getByRole('combobox', { name: 'Explore country' })
  await chooser.selectOption('CZE')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const profile = page.getByRole('region', { name: 'Political profile' })
  const axes = profile.getByRole('table', { name: 'Political axes' })
  const decentralization = axes.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'Decentralization', exact: true }) })
  const civilLiberties = axes.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'Civil liberties', exact: true }) })
  await expect(axes.getByRole('row')).toHaveCount(13)
  await expect(decentralization.getByRole('cell')).toHaveText(['46', '46'])
  await expect(civilLiberties.getByRole('cell').last()).toHaveText('95.7')
  await page.getByRole('combobox', { name: 'Map indicator' }).selectOption('politics-decentralization')
  await expect(page.getByRole('combobox', { name: 'Map indicator' })).toHaveValue('politics-decentralization')
  await profile.locator('summary').filter({ hasText: 'Public preferences' }).click()
  await expect(profile.getByRole('table', { name: 'Distribution of preferences' })).toBeVisible()

  const path = '/api/v1/worlds/world-2000'
  let { date } = await (await request.get(path)).json()
  while (date < '2000-06-01') {
    const response = await postCommand(request, path, { id: randomUUID(), kind: 'month' })
    expect(response.ok()).toBe(true)
    date = (await response.json()).date
  }
  await page.getByRole('button', { name: 'Back to live' }).click()
  const result = await (await request.get(path + '?territory=CZE')).json()
  const profileData = result.countries.find(item => item.id === 'CZE').institutions
  const score = n => n.toLocaleString('en', { maximumFractionDigits: 1 })
  expect(profileData.laws.axes.decentralization).toBe(46)
  await expect(decentralization.getByRole('cell')).toHaveText(['46', score(profileData.practice.axes.decentralization)])
  await expect(civilLiberties.getByRole('cell').last()).toHaveText(score(profileData.practice.axes.civilLiberties))
})

test('links an enacted reform to the dispatch that changed the law', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const institutions = snapshot.countries.find(c => c.id === 'CZE').institutions
    if (institutions) {
      institutions.laws.axes.decentralization = 67
      institutions.practice.axes.decentralization = 52
      institutions.causeId = 'fixture-act'
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.route(/\/world-2000\/event\?eventId=fixture-act/, route => route.fulfill({ json: {
    id: 'fixture-act', date: '2000-01-01', type: 'institutional_reform', countryId: 'CZE',
    title: 'Regional Government Act takes effect', explanation: 'Regional assemblies gain new powers.',
    causeId: null, regionId: null,
  } }))
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const profile = page.getByRole('region', { name: 'Political profile' })
  const axis = profile.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'Decentralization', exact: true }) })
  await expect(axis.getByRole('cell')).toHaveText(['67', '52'])
  await profile.getByRole('button', { name: 'View the institutional change' }).click()
  await expect(page.getByRole('heading', { name: 'Regional Government Act takes effect' })).toBeVisible()
})

test('compares parties and shows regional support and commitments', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  const start = (await (await request.get(path)).json()).date
  for (const month of ['2000-02-01', '2000-03-01']) {
    if (start < month) expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const politics = page.getByRole('region', { name: 'Political life' })
  await politics.getByText('Parties, seats and polls').press('Enter')
  await politics.getByLabel('Party profile').selectOption('CZ5')
  await politics.getByText('Party accounts', { exact: true }).press('Enter')
  await expect(politics.getByText('Public grants', { exact: true })).toBeVisible()
  await politics.getByRole('button', { name: 'Support over time' }).press('Enter')
  await expect(politics.getByRole('img', { name: 'Monthly party support' })).toBeVisible()
  await politics.getByRole('button', { name: 'Compare parties' }).press('Enter')
  const programmes = politics.getByRole('table', { name: 'Programme comparison' })
  await expect(programmes.getByRole('rowheader')).toHaveCount(13)
  await expect(programmes.getByRole('rowheader', { name: 'Scope of government' })).toBeVisible()
  await expect(programmes.getByRole('rowheader', { name: 'Defence spending' })).toBeVisible()
  await expect(programmes).not.toContainText('NaN')
  await expect(politics.getByRole('group', { name: 'Political compass' })).toBeVisible()
  await politics.getByRole('button', { name: 'Voter flows' }).press('Enter')
  await politics.getByText('Regional voting map', { exact: true }).press('Enter')
  await expect(politics.getByRole('img', { name: 'Leading party by region' })).toBeVisible()
  await politics.getByText('Cabinet and legislation').press('Enter')
  await politics.getByText('Government commitments', { exact: true }).press('Enter')
  await expect(politics.getByText(/Tax and service outcomes/)).toBeVisible()
  await politics.getByText('Cabinet timeline', { exact: true }).press('Enter')
  const { countries } = await (await request.get(path + '?territory=CZE')).json()
  const report = countries.find(c => c.id === 'CZE').politics
  expect(report.partiesDetail.samples.length).toBeGreaterThanOrEqual(2)
  expect(report.groups[0]).not.toHaveProperty('participation')
  expect(report.parties[0]).not.toHaveProperty('official')
})

test('shows Ugandan access and nutrition separately from power supply', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('UGA')
  const services = page.locator('details.living-conditions')
  await services.getByText('Basic services and food').press('Enter')
  await expect(services.getByText('Access to electricity')).toBeVisible()
  await expect(services.getByText('Basic drinking water')).toBeVisible()
  await expect(services.getByText('Lowest 20%')).toBeVisible()
  await expect(services.getByText('Foreign transit port')).toBeVisible()
})

test('shows settled Compact grants in the Palau budget', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('PLW')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  const budget = page.getByRole('region', { name: 'National budget accounts' })
  await expect(budget.getByText('Compact operating grants')).toBeVisible()
  await expect(budget).not.toContainText('EU grants received')
  const annual = page.getByRole('region', { name: 'Annual budget', exact: true })
  await annual.getByText(/Budget support agreements.*United States/).click()
  await expect(annual.getByText('Compact operating grants', { exact: true })).toBeVisible()
  await expectNoDataSources(annual)
})

test('paid bilateral interest is a subset of treasury payments', async ({ request, page }) => {
  test.setTimeout(150_000)
  const path = '/api/v1/worlds/world-2000'
  await advanceUntil(request, path, '2000-02-01')
  const data = await (await request.get(path + '?layers=0&territory=BEN&panel=economy')).json()
  const ledger = data.countries.find(c => c.id === 'BEN').publicAccounts
  const p = ledger.months.find(m => m.bilateralInterest > 0)
  expect(p.bilateralInterest).toBeGreaterThan(0)
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption('BEN')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  await panel.getByRole('combobox', { name: 'Účetní období' }).selectOption('m' + p.first)
  await panel.getByRole('button', { name: 'Platby a dluh' }).click()
  await expect(panel.getByText('Z toho úroky z mezivládních půjček')).toBeVisible()
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('coastal rights stay inside fee revenue in a narrow Czech statement', async ({ request, page }) => {
  test.setTimeout(150_000)
  const path = '/api/v1/worlds/world-2000'
  await advanceUntil(request, path, '2000-03-01')
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  for (const [id, key, label] of [['TUV', 'fishingFees', 'Z poplatků za rybolovné licence'],
    ['MDV', 'resortRent', 'Z poplatků za pronájem rekreačních areálů'],
    ['BHR', 'sharedRoyalties', 'Z příjmů za těžbu na sdílených ložiscích ropy']]) {
    const data = await (await request.get(path + '?layers=0&territory=' + id + '&panel=economy')).json()
    const ledger = data.countries.find(c => c.id === id).publicAccounts
    const month = ledger.months.find(m => m[key] > 0)
    const category = key === 'sharedRoyalties' ? 'extraction' : 'fees'
    expect(month[key]).toBeLessThanOrEqual(month.charges.revenue[category] + 1e-6)
    if (ledger.trailing) {
      expect(ledger.trailing[key]).toBeCloseTo(ledger.months.reduce((sum, m) => sum + (m[key] ?? 0), 0), 6)
    }
    await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption(id)
    await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
    await panel.getByRole('combobox', { name: 'Účetní období' }).selectOption('m' + month.first)
    await expect(panel.getByText(label, { exact: true })).toBeVisible()
    await expectNoDataSources(panel)
    expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await page.getByRole('button', { name: 'Zavřít podrobnosti' }).click()
  }
})

test('separates direct regional support from federal receipts and unspent grants', async ({ request, page }) => {
  test.setTimeout(150_000)
  const path = '/api/v1/worlds/world-2000'
  await advanceUntil(request, path, '2000-02-01')
  const data = await (await request.get(path + '?layers=0&territory=FSM&panel=economy')).json()
  const ledger = data.countries.find(c => c.id === 'FSM').publicAccounts
  const p = ledger.months.find(m => m.support?.regional?.services > 0)
  expect(p.support.regional.services).toBeLessThanOrEqual(p.localServices + 1e-6)
  expect(p.support.operating + p.support.projects).toBeLessThanOrEqual(p.charges.revenue.grants + 1e-6)
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption('FSM')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  await panel.getByRole('combobox', { name: 'Účetní období' }).selectOption('m' + p.first)
  await panel.getByText(/Mimo státní rozpočet/).click()
  await expect(panel.getByText('Služby z přímých grantů')).toBeVisible()
  if (p.localInvestment) await expect(panel.getByText('Vybavení pořízené regiony')).toBeVisible()
  if (p.localGrantBalance) await expect(panel.getByText(/Zbývá na objednávky/)).toBeVisible()
  await panel.getByText(/Dohody o rozpočtové podpoře/).click()
  await expect(panel.getByText('Regionům na investice')).toBeVisible()
  await expectNoDataSources(panel)
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('links Bhutan budget receipts to the actual donor in Czech', async ({ request, page }) => {
  test.setTimeout(150_000)
  const path = '/api/v1/worlds/world-2000'
  await advanceUntil(request, path, '2000-02-01')
  const data = await (await request.get(path + '?layers=0&territory=BTN&panel=economy')).json()
  const ledger = data.countries.find(c => c.id === 'BTN').publicAccounts
  const p = ledger.months.at(-1)
  expect(p.support.donor).toBe('IND')
  expect(p.support.operating + p.support.projects).toBeLessThanOrEqual(p.charges.revenue.grants + 1e-6)
  expect(ledger.compact).toBeUndefined()
  await useBasemapOnly(page)
  await page.setViewportSize({ width: 360, height: 790 })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption('BTN')
  await page.getByRole('button', { name: 'Ekonomika', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Roční rozpočet', exact: true })
  await panel.getByRole('combobox', { name: 'Účetní období' }).selectOption('m' + p.first)
  await panel.getByText(/Dohody o rozpočtové podpoře.*Indie/).click()
  await expect(panel.getByText('Provozní podpora podle dohody')).toBeVisible()
  await expect(panel.locator('.budget-support')).not.toContainText('USA')
  await expectNoDataSources(panel)
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('separates resident groups in the Qatari labour market', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('QAT')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  const dashboard = page.getByRole('region', { name: 'Economic dashboard' })
  await dashboard.getByText('Residents and employment').click()
  await expect(dashboard.getByText('Foreign contract workers')).toBeVisible()
  await expect(dashboard.getByText('Citizen unemployment')).toBeVisible()
  await expect(dashboard.getByText('Public / private jobs')).toBeVisible()
  await expect(page.getByText('Banking events', { exact: true })).toHaveCount(0)
  await expect(dashboard).not.toContainText(/\bestimat(?:e|ed|es)\b|≈/i)
})

test('shows Russian pension ages in the settled labour market', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('RUS')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  const dashboard = page.getByRole('region', { name: 'Economic dashboard' })
  await dashboard.getByText('Employment and skills').click()
  await expect(dashboard.getByText('Retirement age (men / women)')).toBeVisible()
  await expect(dashboard.locator('dd').filter({ hasText: /^60(\.0+)? \/ 55(\.0+)?$/ })).toBeVisible()
})

test('counts American federal seats and excludes DC from Congress', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const block = page.locator('details.federal')
  await block.getByText('Federal elections').press('Enter')
  const state = block.getByLabel('State or district')
  await expect(state.locator('option')).toHaveCount(52)
  const budget = block.locator('dl').filter({ hasText: 'Federal budget' })
  await expect(budget.locator('dd').first()).toHaveText('Funded')
  const contests = block.locator('details').filter({ has: page.getByText('Presidential primaries') })
  await contests.locator('summary').press('Enter')
  await expect(contests).toHaveAttribute('open', '')
  await expect(contests.getByText('Delegates', { exact: true }).first()).toBeVisible()
  await expect(contests).not.toContainText(/Bill Clinton|George W\. Bush|Al Gore|primary\//i)
  const seats = block.locator('dl').filter({ hasText: 'House seats' }).locator('dd')
  await expect(seats).toHaveText(['435', '100', '1990'])
  await state.selectOption('US-CA')
  await expect(seats).toHaveText(['52', '2', '1990'])
  await state.selectOption('US-DC')
  await expect(seats).toHaveText(['0', '0', '1990'])
})

test('shows a tied electoral college without reporting a false winner', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000\?[^#]*territory=USA/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const profile = snapshot.countries.find(c => c.id === 'USA')?.politics
    if (profile?.congress) {
      const first = new Set('AK AL AR AZ CA CO CT DC DE FL GA HI IA ID IL IN KS KY LA MA MD ME MI MN MT'.split(' '))
      const states = Object.entries({ ...profile.congress.districts, 'US-DC': 1 }).map(([state, seats]) => {
        const party = first.has(state.slice(3)) ? 'US1' : 'US8'
        return { state, electors: { [party]: seats + 2 }, votes: { [party]: 70 } }
      })
      const delegations = Object.keys(profile.congress.districts).sort().filter(id => id !== 'US-TX')
      profile.presidentialElection = {
        poll: '2000-11-07', winner: '', houseDecision: true, candidates: { US1: 'Democrats', US8: 'Republicans' },
        states,
        division: {
          round: 2, states: 50, present: 50, required: 26, quorum: true,
          delegations: Object.fromEntries(delegations.map((id, i) => [id, i < 25 ? 'US1' : 'US8'])),
          votes: { US1: 25, US8: 24 },
        },
      }
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const block = page.locator('details.federal')
  await block.getByText('Federal elections').press('Enter')
  await expect(block.getByText('Waiting for a majority of state delegations')).toBeVisible()
  await expect(block.getByText('Elected by the House')).toHaveCount(0)
  await expect(block.locator('tbody tr td:last-child')).toHaveText(['269', '269'])
  await expect(block.getByText('Votes needed').locator('..').locator('dd')).toHaveText('26')
  const state = block.getByLabel('State or district')
  await state.selectOption('US-CA')
  const delegation = block.getByText('Delegation vote', { exact: true }).locator('..')
  await expect(delegation).toContainText('Democrats')
  await state.selectOption('US-TX')
  await expect(delegation).toContainText('No majority')
  await state.selectOption('US-DC')
  await expect(delegation).toHaveCount(0)
  await expect(block).not.toContainText('undefined')
})

test('keeps Italian parties separate in electoral alliances', async ({ page, request }) => {
  test.setTimeout(90_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('ITA')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const politics = page.getByRole('region', { name: 'Political life' })
  await politics.getByText('Parties, seats and polls').press('Enter')
  await politics.getByLabel('Party profile').selectOption('IT-DS')
  await expect(politics.getByText('Electoral alliance · Olive Tree')).toBeVisible()
  await politics.getByRole('button', { name: 'Compare parties' }).press('Enter')
  await politics.getByRole('combobox', { name: 'Compare with', exact: true }).selectOption('IT-FI')
  await expect(politics.getByText(/Political rivalry ·/)).toBeVisible()
  await expect(politics.getByText(/Mutual trust ·/)).toBeVisible()
})

test('distinguishes restricted competition from appointed councils', async ({ page, request }) => {
  test.setTimeout(60_000)
  const path = '/api/v1/worlds/world-2000'
  if ((await (await request.get(path)).json()).date === '2000-01-01') {
    expect((await postCommand(request, path, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  }
  await useBasemapOnly(page)
  await page.goto('/')
  const chooser = page.getByRole('combobox', { name: 'Explore country' })
  await chooser.selectOption('CHN')
  await chooseAdditionalSection(page, 'Politics')
  const panel = page.getByRole('region', { name: 'Political life' })
  await expect(panel.getByRole('heading', { name: 'Single-party state' })).toBeVisible()
  await panel.getByText('Representation and opinion blocs').press('Enter')
  await expect(panel.getByText('Outside ballot')).toHaveCount(1)
  await chooser.selectOption('PRK')
  await chooseAdditionalSection(page, 'Politics')
  await expect(panel.getByRole('heading', { name: 'Dynastic personalism' })).toBeVisible()
  await expandSection(panel.locator('details.assembly').filter({ hasText: 'Representation and opinion blocs' }))
  await expect(panel.getByText('Non-competitive selection')).toBeVisible()
  await expect(panel.getByRole('columnheader', { name: 'Poll', exact: true })).toHaveCount(0)
  const controls = page.locator('details.access-profile')
  await controls.getByText('Isolation and living conditions').click()
  await expect(controls.getByText('Political departures this month')).toBeVisible()
  await expect(controls.getByText('Rason')).toBeVisible()
  await expect(controls.getByText('Parallel market rate')).toBeVisible()
  await expectNoDataSources(controls)
  await chooser.selectOption('SAU')
  await chooseAdditionalSection(page, 'Politics')
  await expect(panel.getByRole('heading', { name: 'Absolute monarchy' })).toBeVisible()
  const influence = panel.locator('details').filter({ hasText: 'Power and influence' })
  await expandSection(influence)
  await expect(influence.getByRole('heading', { name: 'Royal court' })).toBeVisible()
  const { countries } = await (await request.get(path + '?territory=SAU')).json()
  const { power, parties } = countries.find(item => item.id === 'SAU').politics
  expect(power.declared).toBeGreaterThan(power.approval)
  expect(parties.every(p => !p.admitted)).toBe(true)
})

test('reads public safety counts, court queues and a civic issue from the live world', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.goto('/')
  const world = '/api/v1/worlds/world-2000'
  const archive = page.getByLabel('Saved snapshot')
  await archive.selectOption('2000-01-01')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Public safety')
  await expect(page.getByText('The first report is published after the monthly close.')).toBeVisible()

  let { date } = await (await request.get(world)).json()
  while (date < '2000-05-01') {
    const response = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(response.ok()).toBe(true)
    date = (await response.json()).date
  }
  await page.getByRole('button', { name: 'Back to live' }).click()
  await expect(page.getByRole('table', { name: 'Crime reporting' })).toBeVisible()
  await expect(page.getByRole('rowheader', { name: 'Property', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Police and courts', exact: true }).click()
  await expect(page.getByLabel('Police and court monthly balance').getByText('Open court cases', { exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Civic life', exact: true }).click()
  const archived = await request.get(world + '/public-safety?territory=CZE&date=2000-01-01')
  const live = await request.get(world + '/public-safety?territory=CZE')
  expect((await archived.json()).months).toEqual([])
  const report = await live.json()
  expect(report.months.at(-1).crime).toHaveLength(4)
  const current = (await (await request.get(world)).json()).countries.find(country => country.id === 'CZE')
  expect(report.population).toBe(current.presentPopulation)
  expect(report.months.at(-1).population).toBeGreaterThan(0)
  if (report.months.length === 12) {
    const recorded = report.months.flatMap(month => month.crime).reduce((sum, item) => sum + item.recorded, 0)
    const exposure = report.months.reduce((sum, item) => sum + item.population, 0) / 12
    expect(report.summary.recordedPer100k).toBeCloseTo(recorded * 100000 / exposure, 8)
  }
  await expect(page.locator('.safety details.ballot')).toHaveCount(report.issues.length)
  if (report.issues.length) {
    const issue = report.issues[0]
    await page.locator('.safety summary').filter({ hasText: issue.request }).first().click()
    await expect(page.locator('.safety .civic-timeline:visible li p:first-of-type')).toHaveText(issue.timeline.map(item => item.detail))
  } else {
    await expect(page.getByText('No civic issues have been recorded.')).toBeVisible()
  }
  for (const id of ['CZ-64', 'CZ-10']) {
    const local = await (await request.get(world + '/public-safety?territory=' + id)).json()
    const expected = report.issues.filter(issue => issue.regionId === id)
    expect(local.issues).toEqual(expected)
    expect(local.summary.openIssues).toBe(expected.filter(issue => issue.status !== 'Resolved').length)
    expect(local.months).toEqual(report.months)
    await page.getByLabel('Explore region').selectOption(id)
    await chooseAdditionalSection(page, 'Public safety')
    await page.getByRole('button', { name: 'Civic life', exact: true }).click()
    await expect(page.locator('.safety details.ballot')).toHaveCount(expected.length)
    if (!expected.length) await expect(page.getByText('No civic issues have been recorded.')).toBeVisible()
  }
})

test('shows a peaceful assembly and the municipal response to a civic request', async ({ page }) => {
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const report = snapshot.countries.find(c => c.id === 'CZE').safety
    if (report) report.issues = [{
      id: 'petition', request: 'Residents request a review of industrial disruption assistance.',
      status: 'Open', regionId: 'CZ-10', authority: 'Municipality', reviewOn: '2000-06-01',
      timeline: [{ date: '2000-01-01', kind: 'Assembly', lowAttendance: 50, highAttendance: 100,
        detail: 'Residents gather peacefully to present their request.', interruptedHours: 0 }],
    }]
    await route.fulfill({ response, json: snapshot })
  })
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Public safety')
  await page.getByRole('button', { name: 'Civic life', exact: true }).click()
  await page.locator('summary').filter({ hasText: 'Residents request a review of industrial disruption assistance.' }).click()
  const timeline = page.locator('.civic-timeline')
  await expect(timeline).toContainText('Residents gather peacefully to present their request.')
  await expect(timeline).not.toContainText('interrupted hours')
  await expect(page.getByLabel('Civic response')).toContainText('Municipality')
})

test('keeps Czech regional indicators and rates without displaying data sources', async ({ page }) => {
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('CZE')
  const overview = page.locator('.territory-overview')
  const rates = overview.getByRole('table', { name: 'Za rok na 1 000 obyvatel' })
  const vitalRates = overview.locator('details').filter({ hasText: 'Porodnost a úmrtnost na začátku hry' })
  await expandSection(vitalRates)
  await expect(rates.getByRole('rowheader')).toHaveCount(14)
  await expect(rates.getByRole('row', { name: /Středočeský kraj/ }).getByRole('cell')).toHaveText(['8,9 ‰', '11,5 ‰'])
  await expect(rates.getByRole('rowheader', { name: 'Ostravský kraj' })).toBeVisible()
  await expect(rates).not.toContainText(/2000|Použito pro|Central Bohemia|Moravian-Silesian|Prague|\d,\d{3}/)
  await expect(overview).not.toContainText(/účetním měsíci|Použito pro/)
  await expect(overview.getByText('Index kupní síly', { exact: true })).toBeVisible()
  await page.getByLabel('Vybrat region', { exact: true }).selectOption('CZ-10')
  await expect(overview.getByText('Pokrytí poptávky po vzdělávání', { exact: true })).toBeVisible()
  await expandSection(vitalRates)
  await expect(rates.getByRole('rowheader')).toHaveCount(1)
  await expect(rates.getByRole('row', { name: /Praha/ }).getByRole('cell')).toHaveText(['8,0 ‰', '11,3 ‰'])
  await expect(overview).not.toContainText(/odhad|≈/i)
  await expectNoDataSources(overview)
})

test('Czech country panels localize settled results, accessible labels and partner searches', async ({ page, request }) => {
  test.setTimeout(120_000)
  await useBasemapOnly(page)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-03-01')
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('CZE')
  const nav = page.locator('.territory-navigation')
  await nav.getByRole('button', { name: 'Ekonomika' }).click()
  const panel = page.locator('.territory-body')
  await expect(panel).toContainText('Dovezené vstupy')
  await expect(panel).not.toContainText(/Imported inputs|Opening route|Germany|Other services/)
  await nav.getByRole('button', { name: 'Politika' }).click()
  const politics = panel.getByRole('region', { name: 'Politický život' })
  await politics.getByText('Strany, mandáty a průzkumy').click()
  await expect(politics.getByRole('meter', { name: 'Občanské svobody' })).toBeVisible()
  await expect(politics).toContainText('Středočeský kraj')
  await expect(politics).not.toContainText(/seats renewed|Pending|Social protection|Elected government/)
  await nav.getByRole('button', { name: 'Diplomacie' }).click()
  await panel.getByText('Vliv a regionální napětí', { exact: false }).click()
  await expect(panel.getByText('Otevřenost integraci')).toBeVisible()
  const relations = panel.locator('.bilateral-relations')
  for (const search of ['nemecko', 'Germany', 'DEU']) {
    await relations.getByRole('searchbox').fill(search)
    await expect(relations.getByRole('rowheader', { name: 'Německo' })).toBeVisible()
  }
  await page.getByRole('button', { name: 'Nastavení', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Jazyk').selectOption('en')
  await page.keyboard.press('Escape')
  await expect(relations.getByRole('rowheader', { name: 'Germany' })).toBeVisible()
  await expect(page.getByLabel('Explore country', { exact: true })).toHaveValue('CZE')
})

test('shows historical vital rates and monthly population changes in Overview', async ({ page, request }) => {
  test.setTimeout(60_000)
  const openingPath = '/api/v1/worlds/world-2000'
  const regional = await (await request.get(openingPath + '?territory=CZ-10&date=2000-01-01')).json()
  expect(regional.populationBalance).toMatchObject({
    month: null, births: null, regions: 1, calibratedRegions: 1,
    baselines: [{ evidence: { areaId: 'CZ-10', year: 2000, regional: true, publisher: 'Český statistický úřad' }, regions: 1 }],
  })

  const live = await (await request.get(openingPath)).json()
  if (live.date === '2000-01-01') {
    const advance = await postCommand(request, openingPath, { id: randomUUID(), kind: 'month' })
    expect(advance.ok()).toBeTruthy()
    expect((await advance.json()).date).toBe('2000-02-01')
  }
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const balance = page.getByRole('region', { name: 'Population balance' })
  await expect(balance).toHaveCount(0)
  await page.getByRole('button', { name: 'Overview', exact: true }).click()
  await expect(balance.getByText('Natural change', { exact: true })).toBeVisible()
  await balance.getByText('Opening birth and death rates').click()
  const rates = balance.getByRole('table', { name: 'Annual rates per 1,000 residents' })
  await expect(rates.getByRole('rowheader')).toHaveCount(14)
  await expect(rates.getByRole('row', { name: /Central Bohemia/ }).getByRole('cell')).toHaveText(['8.9 ‰', '11.5 ‰'])
  await expect(rates).not.toContainText(/2000|Applied to/)
  await expectNoDataSources(balance)
  const [profile, snapshot] = await Promise.all([
    request.get(openingPath + '/security?territory=CZE').then(response => response.json()),
    request.get(openingPath + '?territory=CZE', { timeout: 20_000 }).then(response => response.json()),
  ])
  const country = snapshot.countries.find(item => item.id === 'CZE')
  expect(snapshot.populationBalance).toEqual(profile.populationBalance)
  expect(profile.populationBalance.births).toBeGreaterThan(0)
  expect(profile.populationBalance.baselineDeaths).toBeGreaterThan(profile.populationBalance.births)
  expect(profile.populationBalance.settledRegions).toBe(country.regions.length)
  expect(profile.populationBalance.baselines).toHaveLength(14)
  expect(profile.populationBalance.baselines.find(row => row.evidence.areaId === 'CZ-63')).toMatchObject({
    evidence: { regional: true, source: expect.stringContaining('#page=83') },
    birthsPerThousand: 9.137863, deathsPerThousand: 10.316322,
  })
  expect(country.presentPopulation).toBe(country.regions.reduce((sum, region) => sum + region.presentPopulation, 0))
  const settled = profile.vitalBalances.filter(item => item.record.month === snapshot.populationBalance.month)
  expect(snapshot.populationBalance.births).toBe(settled.reduce((sum, item) => sum + item.record.lastMonthBirths, 0))
  expect(snapshot.populationBalance.baselineDeaths).toBe(settled.reduce((sum, item) => sum + item.record.lastMonthDeaths, 0))
  await expect(balance.locator('time')).toHaveAttribute('datetime', snapshot.populationBalance.month)
  for (const [label, count] of [['Births', snapshot.populationBalance.births], ['Deaths from ordinary causes', snapshot.populationBalance.baselineDeaths]]) {
    await expect(balance.getByText(label, { exact: true }).locator('..').getByRole('definition')).toHaveText(new Intl.NumberFormat('en').format(count))
  }
  const natural = snapshot.populationBalance.births - snapshot.populationBalance.baselineDeaths
  await expect(balance.getByText('Natural change', { exact: true }).locator('..').getByRole('definition')).toHaveText(new Intl.NumberFormat('en').format(natural))
})

test('opens trade consultations and records both governments agreeing to a settlement', async ({ page, request }) => {
  const opening = await (await request.get('/api/v1/worlds/world-2000/security?territory=GEO&date=2000-01-01')).json()
  expect(opening.trade.forums).toContainEqual(expect.objectContaining({ id: 'WTO', member: false, memberSince: null }))
  expect(opening.trade.cases).toHaveLength(0)
  expect(opening.trade.consultationPartners).toHaveLength(0)
  const archivedMember = await (await request.get('/api/v1/worlds/world-2000/security?territory=KEN&date=2000-01-01')).json()
  expect(archivedMember.trade.forums).toContainEqual(expect.objectContaining({ id: 'WTO', member: true }))
  expect(archivedMember.trade.consultationPartners).toHaveLength(0)
  const member = await (await request.get('/api/v1/worlds/world-2000/security?territory=USA')).json()
  expect(member.trade.forums).toContainEqual(expect.objectContaining({ id: 'WTO', member: true }))
  expect(member.trade.consultationPartners).toContainEqual(expect.objectContaining({ id: 'CAN' }))
  expect(member.trade.consultationPartners).not.toContainEqual(expect.objectContaining({ id: 'USA' }))
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  const date = page.getByTestId('simulation-date')
  await expect(date).toHaveText(/\d+ \w+ \d{4}/)
  if (await date.textContent() === '1 January 2000') {
    await page.getByRole('button', { name: 'Next month' }).click()
    await expect(date).toHaveText('1 February 2000')
  }
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('VES')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const docket = page.getByRole('region', { name: 'Trade dispute settlement' })
  await docket.getByRole('button', { name: 'Request consultations' }).click()
  await expect(docket.getByText('Consultations requested', { exact: true })).toBeVisible()
  await expect(docket.getByRole('button', { name: 'Request a panel' })).toHaveCount(0)
  await docket.getByRole('button', { name: 'View Arvenia trade cases' }).click()
  await docket.getByRole('button', { name: 'Reply to the request' }).click()
  await docket.getByRole('button', { name: 'Begin consultations' }).click()
  await docket.getByRole('button', { name: 'Confirm settlement' }).click()
  await expect(docket.getByText('Arvenia confirmed settlement', { exact: true })).toBeVisible()
  await expect(docket.getByText('Settled by agreement', { exact: true })).toHaveCount(0)
  await docket.getByRole('button', { name: 'View Vesper trade cases' }).click()
  await docket.getByRole('button', { name: 'Confirm settlement' }).click()
  await expect(docket.getByText('Settled by agreement', { exact: true })).toBeVisible()
  const archived = await (await request.get('/api/v1/worlds/m4-laboratory/security?territory=VES&date=2000-01-01')).json()
  expect(archived.trade.cases).toHaveLength(0)
})

test('opens a modeled WTO case between current members in World 2000', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('KEN')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const docket = page.getByRole('region', { name: 'Trade dispute settlement' })
  const partners = docket.getByRole('combobox', { name: 'Consultation partner' })
  await partners.selectOption('CAN')
  await docket.getByRole('button', { name: 'Open consultations' }).click()
  const tradeCase = docket.getByRole('region', { name: 'Modeled trade consultations' })
  await expect(tradeCase.getByText('Consultations requested')).toBeVisible()
  await expect(tradeCase.getByText(/Kenya .*Canada/)).toBeVisible()
})

test('shows historical WTO disputes by date with the original complainants', async ({ request, page }) => {
  test.setTimeout(75_000)
  const world = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(world + '/security?territory=USA&date=2000-01-01')).json()
  expect(opening.trade.archive).toEqual([])
  let { date } = await (await request.get(world)).json()
  while (date < '2000-12-01') {
    const advance = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(advance.ok()).toBeTruthy()
    date = (await advance.json()).date
  }

  const german = await (await request.get(world + '/security?territory=DEU')).json()
  expect(german.trade.archive).toHaveLength(1)
  expect(german.trade.archive[0]).toMatchObject({ id: 'ds214', complainant: 'European Communities' })
  expect(german.trade.cases).toHaveLength(0)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const docket = page.getByRole('region', { name: 'Trade dispute settlement' })
  await docket.getByText('DS214 · Safeguards on steel wire rod and line pipe', { exact: true }).click()
  await expect(docket.getByText('European Communities (complainant) · United States (respondent)')).toBeVisible()
  await expect(docket.getByText('European Communities requested consultations', { exact: true })).toBeVisible()
  await expectNoDataSources(docket)
  if (date < '2001-08-08')
    await expect(docket.getByText('European Communities requested a panel', { exact: true })).toHaveCount(0)
})

test('shows settled migration and reconciles arrival and departure totals', async ({ request, page }) => {
  const opening = await (await request.get('/api/v1/worlds/m4-laboratory?date=2000-01-01')).json()
  expect(opening.countries.find(item => item.id === 'VES').migration).toBeNull()
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  const date = page.getByTestId('simulation-date')
  await expect(date).toHaveText(/\d+ \w+ \d{4}/)
  if (await date.textContent() === '1 January 2000') {
    await page.getByRole('button', { name: 'Next month' }).click()
    await expect(date).toHaveText('1 February 2000')
  }
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('VES')
  const details = page.getByRole('complementary', { name: 'Territory details' })
  await expect(details.getByText('Arrivals', { exact: true })).toBeVisible()
  await details.getByText('Migration routes', { exact: true }).click()
  await expect(details.getByText(/North Coast → West Bay/)).toBeVisible()
  const snapshot = await (await request.get('/api/v1/worlds/m4-laboratory?territory=VES-01&regionalMetrics=true')).json()
  const arv = snapshot.countries.find(item => item.id === 'ARV')
  const vesper = snapshot.countries.find(item => item.id === 'VES')
  expect(snapshot.migrationRoutes).toHaveLength(1)
  expect(snapshot.migrationRoutes[0]).toMatchObject({ fromId:'ARV-01', from:'North Coast', toId:'VES-01', to:'West Bay' })
  expect(arv.migration.departures).toBe(vesper.migration.arrivals)
  expect(vesper.regions.find(item => item.id === 'VES-01').migration.arrivals).toBe(vesper.migration.arrivals)
  if (snapshot.migrationRoutes[0].moved > 0) {
    await details.getByRole('button', { name: 'View dispatch' }).click()
    await expect(details.getByRole('heading', { name: 'Residents relocate', exact: true })).toBeVisible()
  }
})

test('takes a trade panel from a request to an adopted finding', async ({ request, page }) => {
  test.setTimeout(60_000)
  const world = '/api/v1/worlds/m4-laboratory'
  const advance = async kind => {
    const response = await postCommand(request, world, { id: randomUUID(), kind })
    expect(response.ok()).toBeTruthy()
    return (await response.json()).date
  }
  let { date } = await (await request.get(world)).json()
  while (date < '2000-01-03') date = await advance('step')
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('LYD')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const docket = page.getByRole('region', { name: 'Valley commercial staple restriction' })
  await docket.getByRole('button', { name: 'Request consultations' }).click()
  await expect(docket.getByText('Consultations requested', { exact: true })).toBeVisible()
  const earliest = await docket.getByText('Earliest panel request under current status').locator('..').locator('dd').textContent()
  while (date < earliest) date = await advance('step')
  await docket.getByRole('button', { name: 'Request a panel' }).click()
  await expect(docket.getByText('Panel requested', { exact: true })).toBeVisible()
  await expect(docket.getByText('Report circulated', { exact: true })).toHaveCount(0)
  for (let day = 0; day < 17; day++) date = await advance('step')
  await expect(docket.getByRole('button', { name: 'File an appeal' })).toBeVisible()
  for (let day = 0; day < 20; day++) date = await advance('step')
  await expect(docket.getByText('Report adopted', { exact: true })).toBeVisible()
  await expect(docket.getByRole('button', { name: 'File an appeal' })).toHaveCount(0)
  await expect(docket.getByRole('button', { name: 'Implement the finding' })).toHaveCount(0)
  await docket.getByText('Monthly trade impact', { exact: true }).click()
  await expect(docket.getByText('Export receipts forgone')).toBeVisible()
  if (date < '2000-03-01') {
    await docket.getByRole('button', { name: 'View Arvenia trade cases' }).click()
    await docket.getByRole('button', { name: 'Implement the finding' }).click()
    await expect(docket.getByText('Implementation ordered', { exact: true })).toBeVisible()
    await advance('step')
    await expect(docket.getByText('Measure withdrawn', { exact: true })).toBeVisible()
    await docket.getByRole('button', { name: 'View Lydia trade cases' }).click()
    await docket.getByRole('button', { name: 'Request a compliance review' }).click()
    for (let day = 0; day < 7; day++) await advance('step')
    await expect(docket.getByText('Measure no longer in force', { exact: false })).toBeVisible()
    await expect(docket.getByText('Case closed', { exact: true })).toBeVisible()
  } else {
    await expect(docket.getByText('Case closed', { exact: true })).toBeVisible()
    await expect(docket.getByText('Measure withdrawn', { exact: true })).toHaveCount(0)
  }
})

test('separates currency denominations from autonomous monetary and membership decisions', async ({ request, page }) => {
  test.setTimeout(300_000)
  const world = '/api/v1/worlds/world-2000'
  const profile = async (id, date) => {
    const response = await request.get(world + '/profile', { params: { territory: id, ...(date ? { date } : {}) } })
    expect(response.ok()).toBeTruthy()
    return (await response.json()).currency
  }
  const opening = '2000-01-01'
  const timorAtOpening = { officialCurrency: null, cash: ['IDR', 'USD', 'AUD'], paymentsAuthority: null }
  expect(await profile('TLS', opening)).toMatchObject(timorAtOpening)
  const adopted = '2001-01-01'
  const changeover = '2002-01-01'
  await advanceUntil(request, world, changeover)
  expect((await profile('TJK', opening)).displayUnit ?? null).toBeNull()
  expect((await profile('TJK', adopted)).displayUnit).toEqual({ code: 'TJS', divisor: 1000 })
  expect((await (await request.get(world)).json()).currencyUnits.TJR).toEqual({ code: 'TJS', divisor: 1000 })
  const wto = async (territory, date) => {
    const response = await request.get(world + '/profile', { params: { territory, date } })
    expect(response.ok()).toBeTruthy()
    return (await response.json()).organizations.find(item => item.id === 'WTO')
  }
  expect(await wto('TWN', opening)).toBeUndefined()
  const baseline = await wto('CZE', opening)
  expect(baseline.memberCount).toBe(135)
  const current = await wto('CZE', changeover)
  // Two annual reviews cannot complete all three stages of a fresh application.
  for (const id of ['TWN', 'MDA', 'ARM']) {
    const application = await wto(id, changeover)
    if (application) {
      expect(application.memberSince).toBeNull()
      expect(['Applicant', 'Recommended', 'Withdrawn']).toContain(application.participationStatus)
      expect(application.memberCount).toBe(current.memberCount)
    }
  }
  expect(await profile('GRC', opening)).toMatchObject({ officialCurrency: null, peg: null, cash: ['GRD'] })
  const greek = await profile('GRC', adopted)
  const german = await profile('DEU', adopted)
  if (greek.officialCurrency === 'EUR') {
    expect(greek).toMatchObject({ peg: { anchor: 'EUR' }, cash: ['EUR'] })
    expect(greek.unitsPerDollar).toBeCloseTo(german.unitsPerDollar * greek.peg.ratio, 8)
    expect(greek.policyRate).toBe(german.policyRate)
    expect(german.members).toContain('Greece')
  } else {
    expect(greek).toMatchObject({ officialCurrency: null, peg: null, cash: ['GRD'] })
    expect(german.members).not.toContain('Greece')
  }
  expect(await profile('TLS', changeover)).toMatchObject(timorAtOpening)

  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('TLS')
  await chooseAdditionalSection(page, 'Economy')
  const report = page.getByRole('region', { name: 'Currency and monetary policy' })
  const official = report.getByText('Official currency', { exact: true }).locator('..').getByRole('definition')
  const cash = report.getByText('Cash currencies', { exact: true }).locator('..').getByRole('definition')
  await expect(cash).toHaveText('IDR, USD, AUD')
  await expect(official).toHaveCount(0)
  await page.getByLabel('Saved snapshot').selectOption(opening)
  await expect(cash).toHaveText('IDR, USD, AUD')
})

test('opens the local fleet before the national overview and separates current counts from the archive', async ({ request, page }) => {
  const world = '/api/v1/worlds/m4-laboratory'
  const historical = await (await request.get('/api/v1/worlds/world-2000/security?territory=AUS&date=2000-01-01')).json()
  expect(historical.navalInventory).toMatchObject([{ submarines: 4, aircraftCarriers: null, observedOn: '1999-06-30' }])
  expect(historical.equipment).toEqual(expect.arrayContaining([
    expect.objectContaining({ category: 'Submarines', count: 4, level: null, observedOn: '1999-06-30' }),
  ]))

  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const marker = page.getByRole('button', { name: 'Lydia · Navy · Submarines 2', exact: true })
  await expect(marker).toBeVisible()
  await expect(marker.locator('.unit-icon')).toBeVisible()
  await expect(marker).toHaveText('100')
  await marker.click()
  const detail = page.getByRole('complementary', { name: 'Fleet · Capital Shore' })
  await expect(detail.getByRole('heading', { name: 'Lydia', exact: true })).toBeVisible()
  await expect(detail.locator('dl > div').filter({ hasText: 'Naval personnel' }).getByRole('definition')).toHaveText('100')
  await expect(detail.locator('dl > div').filter({ hasText: 'Submarines' }).getByRole('definition')).toHaveText('2')
  await expect(detail.getByRole('table', { name: 'Naval formations' })).toContainText('Capital Shore')
  const vessels = detail.getByRole('table', { name: 'Equipment inventory' })
  const local = await (await request.get(world + '/armies/LYD/LYD-02?date=2000-01-01')).json()
  const groups = ['SurfaceShips', 'AircraftCarriers', 'Submarines']
    .flatMap(category => local.equipment.find(entry => entry.category === category).groups)
  await expect(vessels.getByRole('rowheader').locator('svg')).toHaveCount(new Set(groups.map(group => group.type)).size)
  expect(await vessels.getByRole('rowheader').evaluateAll(headers => headers.reduce((n, th) => n + th.rowSpan, 0))).toBe(groups.length)
  await expect(vessels.getByRole('cell')).toHaveText(groups.flatMap(group => [String(group.count), group.techPower + ' / 100']))
  await expect(vessels.getByRole('rowheader', { name: 'Aircraft carriers' }).locator('svg')).toBeVisible()
  await expect(vessels.getByRole('rowheader', { name: 'Submarines' }).first().locator('svg')).toBeVisible()
  await expect(vessels.getByRole('rowheader', { name: 'Patrol and support ships' }).first().locator('svg')).toBeVisible()
  await expect(vessels.getByRole('rowheader', { name: 'Surface combatants' }).first().locator('svg')).toBeVisible()
  await expect(vessels.getByRole('rowheader', { name: /^(Aircraft|Tanks|Armored vehicles)$/ })).toHaveCount(0)
  expect(local.carrierAirGroups).toMatchObject([{ ship: 1, fighters: 2, aboard: 2, flight: null }])
  await expect(detail.locator('.carrier-aviation')).toContainText('Aircraft carrier 1')
  await expect(detail.locator('.carrier-aviation .totals b')).toHaveText([String(local.carrierAirGroups[0].aboard)])
  await expect(detail.locator('.carrier-aviation svg')).toBeVisible()
  await expect(page.getByRole('region', { name: 'Military', exact: true })).toHaveCount(0)
  await expect(detail.getByRole('region', { name: 'Regional equipment' })).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(marker).toBeFocused()
  await marker.click()
  await detail.getByRole('button', { name: 'National military overview' }).click()
  const fleet = page.getByRole('region', { name: 'Naval fleet' })
  const value = label => fleet.getByText(label, { exact: true }).locator('..').getByRole('definition')
  await expect(value('Surface fleet')).toHaveText('6')
  await expect(value('Of which aircraft carriers')).toHaveText('1')
  await expect(fleet.locator('.carrier-aviation .totals b')).toHaveText([String(local.carrierAirGroups[0].aboard)])
  await expect(value('Submarines')).toHaveText('2')
  const inventory = page.getByRole('table', { name: 'Equipment inventory' })
  async function checkInventory(name, count, level) {
    const row = inventory.getByRole('row').filter({ has: page.getByRole('rowheader', { name, exact: true }) })
    await expect(row.getByRole('cell').first()).toHaveText(String(count))
    await expect(row.locator('.equipment-score')).toHaveText(level + ' / 100')
    await expect(row.getByRole('button', { name: name + ' breakdown' })).toHaveAttribute('aria-expanded', 'false')
  }
  await checkInventory('Tanks', 24, 50)
  await checkInventory('Other surface ships', 5, 55)
  await checkInventory('Aircraft carriers', 1, 60)
  await expect(fleet.getByRole('table', { name: 'Fleet history' })).toHaveCount(0)

  let { date } = await (await request.get(world)).json()
  while (date < '2000-03-01') {
    const advance = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(advance.ok()).toBeTruthy()
    date = (await advance.json()).date
  }
  await page.getByLabel('Saved snapshot').selectOption('')
  await expect(fleet.getByRole('table', { name: 'Fleet history' }).getByRole('row')).toHaveCount(3)
  await expect(page.getByRole('button', { name: 'Lydia · Navy · Submarines 3', exact: true })).toBeVisible()
  await expect(value('Of which submarine spending')).toBeVisible()
  await checkInventory('Submarines', 3, 62)
  const state = await (await request.get(world + '/security?territory=LYD')).json()
  const navy = state.defense.composition.services.find(service => service.plan.branch === 'Navy')
  expect(navy.plan.submarinePersonnel).toBe(45)
  expect(navy.plan.personnel).toBe(150)
  const spending = state.defense.composition.services.reduce((total, service) => total + service.spent, 0)
  expect(spending).toBeCloseTo(state.defense.lastMonthlySpending, 9)
  const battles = await (await request.get(world + '/battles?region=LYD-01')).json()
  const battle = battles[0]
  const days = await (await request.get(world + '/battles/' + encodeURIComponent(battle.id) + '/history?date=2000-01-10')).json()
  const timeline = await (await request.get(world + '/battles/' + encodeURIComponent(battle.id) +
    '/history?date=2000-01-10&timeline=true')).json()
  const point = ({ date, status, score, decision }) => ({ date, status, score, decision })
  expect(timeline.map(point)).toEqual(days.map(point))
  expect(timeline.some(day => 'calculation' in day || 'participation' in day)).toBeFalsy()
  const calculation = days.find(day => day.calculation?.equipment?.length)?.calculation
  expect(calculation?.equipment).toEqual(expect.arrayContaining([
    expect.objectContaining({ category: 'Tanks', type: 'MainBattleTanks', unitsA: expect.any(Number), unitsB: expect.any(Number) }),
    expect.objectContaining({ category: 'Tanks', opposingCategory: 'Aircraft' }),
    expect.objectContaining({ category: 'Aircraft', opposingCategory: 'Tanks' }),
    expect.objectContaining({ category: 'Aircraft', opposingCategory: 'AircraftCarriers' }),
    expect.objectContaining({ category: 'SurfaceShips', opposingCategory: 'Submarines' }),
  ]))
  expect(calculation?.equipment).not.toContainEqual(
    expect.objectContaining({ category: 'Submarines', opposingCategory: 'SurfaceShips' }),
  )
})

test('shows bank withdrawals, a lending freeze and the subsequent liquidity recovery', async ({ request, page }) => {
  const world = '/api/v1/worlds/m4-laboratory'
  const opening = '2000-01-01'
  const historical = await request.get('/api/v1/worlds/world-2000', { params: { territory: 'CZE', date: opening } })
  expect(historical.ok()).toBeTruthy()
  expect((await historical.json()).countries.find(country => country.id === 'CZE').banking).toMatchObject({
    balanceOn: '1999-12-31', balance: { assets: 2533778, liabilitiesAndEquity: 2533778 }, flows: null,
  })

  const advance = async through => {
    let { date } = await (await request.get(world)).json()
    while (date < through) {
      const response = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
      expect(response.ok()).toBeTruthy()
      date = (await response.json()).date
    }
    expect(date.slice(0, 7)).toBe(through.slice(0, 7))
    const snapshot = await request.get(world, { params: { territory: 'LYD' } })
    expect(snapshot.ok()).toBeTruthy()
    return (await snapshot.json()).countries.find(country => country.id === 'LYD').banking
  }
  const crisis = await advance('2000-05-01')
  expect(crisis).toMatchObject({ liquidityConstrained: true, flows: { month: '2000-04-01', newLoans: 0 } })
  expect(crisis.flows.unpaidWithdrawals).toBeGreaterThan(0)

  await page.goto('/')
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('LYD')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  const sector = page.getByRole('region', { name: 'Banking sector' })
  await expect(sector.getByText('Constrained by liquidity', { exact: true })).toBeVisible()
  await sector.getByText('April 2000 banking flows', { exact: true }).click()
  await expect(sector.getByText('Withdrawals awaiting payment', { exact: true })).toBeVisible()

  const reopened = await advance('2000-07-01')
  expect(reopened).toMatchObject({ liquidityConstrained: false, flows: {
    month: '2000-06-01', unpaidWithdrawals: 0, assetSaleProceeds: 4800, assetSaleLoss: 200,
  } })
  expect(reopened.flows.newLoans).toBeGreaterThan(0)
  await expect(sector.getByText('June 2000 banking flows', { exact: true })).toBeVisible()
  await expect(sector.getByText('Constrained by liquidity', { exact: true })).toHaveCount(0)
  await page.getByLabel('Saved snapshot').selectOption(opening)
  await expect(sector.getByText(opening, { exact: true })).toBeVisible()
  await expect(sector.getByText(/banking flows/)).toHaveCount(0)
})

async function advanceUntil(request, url, through) {
  let { date } = await (await request.get(url)).json()
  while (date < through) {
    const step = date.slice(0, 7) === through.slice(0, 7)
    const response = await postCommand(request, url, { id: randomUUID(), kind: step ? 'step' : 'month' })
    expect(response.ok()).toBeTruthy()
    date = (await response.json()).date
  }
}

test('pages passenger routes and finds intermediate stops without losing the territory header', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=USA&layers=10')).json()
  const scope = new Set(view.countries.find(c => c.id === 'USA').regions.map(r => r.id))
  const local = e => e && scope.has(e.id)
  const routes = view.passengerRoutes.filter(r => [r.from,r.to,r.operator,r.gateway,r.departure].some(local))
  const trips = r => r.flow.overnightTrips + r.flow.dayTrips
  const byTrips = routes.slice().sort((a,b) => trips(b) - trips(a))
  expect(routes.length).toBeGreaterThan(36)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await chooseAdditionalSection(page, 'Tourism')
  const panel = page.getByRole('region',{name:'Passenger routes'})
  const rows = panel.locator('tbody tr')
  const status = panel.getByRole('status')
  const jump = panel.getByLabel('Page of routes')
  await expect(rows).toHaveCount(12)
  await expect(status).toContainText(routes.length.toLocaleString('en'))
  await expect(rows.first()).toHaveAttribute('data-route',byTrips[0].routeId)
  await jump.fill('3')
  await jump.press('Enter')
  await expect(rows.first()).toHaveAttribute('data-route',byTrips[24].routeId)
  const header = page.locator('.territory-title h2')
  await panel.locator('.route-footer').getByRole('button',{name:'Previous'}).click()
  await expect(jump).toHaveValue('2')
  await expect(header).toBeInViewport()
  await expect(page.locator('.folio-nav')).toBeInViewport()
  await page.setViewportSize({width:320,height:568})
  await panel.getByRole('button',{name:/Filters and sorting/}).click()
  await panel.getByLabel('Main transport').selectOption('air')
  await expect(jump).toHaveValue('1')
  await panel.getByLabel('Route filter').selectOption('via')
  const transfers = routes.filter(r => r.flow.mode === 'air' && [r.departure,r.gateway].some(local))
  expect(transfers.length).toBeGreaterThan(0)
  await expect(status).toContainText(transfers.length + ' / ' + routes.length.toLocaleString('en'))
  await expect(status).toContainText(transfers.reduce((sum,r) => sum + trips(r),0).toLocaleString('en'))
  await panel.getByLabel('Sort routes by').selectOption('capacity')
  const busiest = transfers.sort((a,b) => b.flow.passengerCapacity - a.flow.passengerCapacity)[0]
  await expect(rows.first()).toHaveAttribute('data-route',busiest.routeId)
  const search = panel.getByRole('searchbox')
  const stop = [busiest.departure,busiest.gateway].find(local)
  await search.fill(stop.name)
  await expect(rows.first()).toContainText(stop.name)
  await search.fill('zzzz-unserved')
  await expect(rows).toHaveCount(0)
  await expect(panel).toContainText('No routes found')
  await panel.getByRole('button',{name:'Reset filters'}).click()
  await expect(rows).toHaveCount(12)
  await expect(rows.first()).toHaveAttribute('data-route',byTrips[0].routeId)
  await panel.locator('.route-footer').getByRole('button',{name:'Next'}).click()
  await expect(jump).toHaveValue('2')
  await expect(header).toBeInViewport()
  expect(await panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  expect(await page.locator('.inspector').evaluate(el => el.scrollTop)).toBe(0)
})

test('combines only movements with the same traffic and direction and preserves each restriction', () => {
  const request = { fromTerminalId:'A',toTerminalId:'B',traffic:'food',requested:60,delivered:55,causeId:'shortage' }
  const recovered = { ...request, requested:40,delivered:40,causeId:null }
  const links = terminalLinks([request,recovered,{...request,traffic:'energy'},
    {...request,fromTerminalId:'B',toTerminalId:'A'}, {...recovered,toTerminalId:'C'}])
  expect(links).toHaveLength(4)
  expect(new Set(links.map(l => l.key)).size).toBe(4)
  expect(links[0]).toMatchObject({requested:100,delivered:95,movements:[request,recovered]})
  expect(request.delivered).toBe(55)
})

test('filters terminal movements by direction and follows the actual destination on a small screen', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=USA&layers=10')).json()
  const scope = new Set(view.countries.find(c => c.id === 'USA').regions.map(r => r.id))
  const {terminals, movements} = view.civilTransport
  const outgoing = new Map(), incoming = new Map()
  for (const row of movements) {
    outgoing.set(row.fromTerminalId, (outgoing.get(row.fromTerminalId) ?? 0) + 1)
    incoming.set(row.toTerminalId, (incoming.get(row.toTerminalId) ?? 0) + 1)
  }
  const busiest = terminals.map(t => t.terminal).filter(t => t.mode === 'airport' && scope.has(t.regionId))
    .sort((a,b) => (outgoing.get(b.id) ?? 0) - (outgoing.get(a.id) ?? 0))[0]
  const flights = movements.filter(m => m.fromTerminalId === busiest.id).sort((a,b) => b.delivered - a.delivered)
  expect(flights.length).toBeGreaterThan(12)
  const flight = flights.find(f => incoming.get(f.toTerminalId) > 6)
  const destination = terminals.find(t => t.terminal.id === flight.toTerminalId).terminal
  await page.setViewportSize({width:320,height:568})
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await chooseAdditionalSection(page, 'Terminals')
  const panel = page.getByRole('region',{name:'Civil terminals'})
  await panel.getByRole('combobox',{name:'Civil terminal',exact:true}).selectOption(busiest.id)
  await expect(panel.getByRole('heading', {name:busiest.name,exact:true})).toBeVisible()
  const capacity = panel.getByRole('table',{name:'Terminal capacity'})
  await expect(capacity).toContainText(busiest.monthlyCapacity.passengers.toLocaleString('en'))
  expect(await capacity.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  const links = panel.getByRole('region',{name:'Connected routes'})
  const rows = links.locator('tbody tr')
  await links.getByRole('button',{name:/Filters and sorting/}).click()
  await links.getByLabel('Direction').selectOption('out')
  await expect(links.getByRole('status')).toContainText(flights.length + ' / ')
  await expect(rows).toHaveCount(12)
  await links.getByRole('button',{name:'Next routes'}).click()
  await expect(links.getByLabel('Page of routes')).toHaveValue('2')
  const go = rows.first().getByRole('button',{name:/Open terminal/})
  const onward = await go.getAttribute('aria-label')
  const back = page.getByRole('button',{name:'Back to ' + busiest.name,exact:true})
  await go.click()
  await back.click()
  await expect(links.getByLabel('Page of routes')).toHaveValue('2')
  await expect(links.getByLabel('Direction')).toHaveValue('out')
  await expect(go).toHaveAttribute('aria-label',onward)
  await expect(go).toBeFocused()
  await expect(go).toBeInViewport()
  await links.getByRole('searchbox').fill(destination.name)
  await expect(rows.first()).toContainText(destination.name)
  await rows.first().getByRole('button',{name:/Open terminal/}).click()
  await expect(panel.getByRole('heading',{name:destination.name,exact:true})).toBeVisible()
  await expect(panel.getByRole('heading',{name:busiest.name,exact:true})).toHaveCount(0)
  expect(await page.locator('.inspector').evaluate(el => el.scrollTop)).toBe(0)
  await back.click()
  await expect(links.getByRole('searchbox')).toHaveValue(destination.name)
  await expect(go).toBeFocused()
  await go.click()
  await expect(panel.getByRole('heading',{name:destination.name,exact:true})).toBeVisible()
  await links.getByRole('button',{name:/Filters and sorting/}).click()
  await links.getByLabel('Direction').selectOption('in')
  await links.getByRole('searchbox').fill(busiest.name)
  await rows.first().getByRole('button',{name:/Open terminal/}).click()
  await expect(panel.getByRole('heading',{name:busiest.name,exact:true})).toBeVisible()
  await expect(links.getByRole('searchbox')).toHaveValue('')
})

test('filters regional migration and food routes and totals every matching page on a phone', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=USA&layers=1')).json()
  const scope = new Set(view.countries.find(c => c.id === 'USA').regions.map(r => r.id))
  const incoming = view.migrationRoutes.filter(r => !scope.has(r.fromId) && scope.has(r.toId))
  expect(incoming.length).toBeGreaterThan(12)
  await page.setViewportSize({ width:320, height:568 })
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await page.getByText('Migration routes',{ exact:true }).click()
  const migration = page.getByRole('region',{ name:'Migration routes',exact:true })
  const total = (rows, key) => rows.reduce((sum,r) => sum + r[key],0).toLocaleString('en',{maximumFractionDigits:2})
  await migration.getByRole('button',{name:/Filters and sorting/}).click()
  await migration.getByLabel('Direction').selectOption('in')
  await migration.getByRole('button',{name:/Filters · 1/}).click()
  await expect(migration.getByLabel('Direction')).toBeHidden()
  await expect(migration.getByRole('searchbox')).toBeVisible()
  await expect(migration.getByRole('status')).toContainText('Moved ' + total(incoming,'moved'))
  await expect(migration.getByRole('listitem')).toHaveCount(12)
  await migration.getByRole('button',{name:'Next routes'}).click()
  await expect(migration.getByLabel('Page of routes')).toHaveValue('2')
  await migration.getByRole('searchbox').fill(incoming[0].toId.toLowerCase())
  const same = incoming.filter(r => r.toId === incoming[0].toId)
  await expect(migration.getByRole('status')).toContainText('Moved ' + total(same,'moved'))
  await expect(migration.getByRole('listitem').first()).toContainText(incoming[0].to)
  await migration.getByRole('button',{name:/Filters · 1/}).click()
  await migration.getByRole('combobox',{name:'Sort routes by'}).selectOption('requested')
  const largest = Math.max(...same.map(r => r.requested))
  await expect(migration.getByRole('listitem').first()).toContainText('Requested moves ' + largest.toLocaleString('en'))
  expect(await migration.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBeTruthy()
  await chooseAdditionalSection(page, 'Food')
  const external = view.foodMarket.routes.filter(r => scope.has(r.from.id) !== scope.has(r.to.id))
  const busy = external.filter(r => r.delivered > 0)
  expect(busy.length).toBeGreaterThan(12)
  await page.getByText('External trade routes',{exact:true}).click()
  const food = page.getByRole('region',{name:'External trade routes'})
  const status = food.getByRole('status')
  await food.getByRole('button',{name:/Filters and sorting/}).click()
  await food.getByLabel('Route status').selectOption('busy')
  await expect(status).toContainText('Routes · ' + busy.length.toLocaleString('en'))
  await expect(status).toContainText('Dispatched ' + total(busy,'delivered'))
  const first = busy.sort((a,b) => b.delivered - a.delivered)[0]
  await expect(food.getByRole('listitem').first()).toContainText(first.from.name + ' → ' + first.to.name)
  await food.getByRole('searchbox').fill('no such port')
  await expect(food.getByRole('listitem')).toHaveCount(0)
  await expect(food.getByText('No routes match these filters.')).toBeVisible()
  await food.getByRole('button',{name:'Reset filters'}).click()
  await expect(status).toContainText('Routes · ' + external.length.toLocaleString('en'))
  await food.getByLabel('Route status').selectOption('sea')
  await expect(status).toContainText('Dispatched ' + total(external.filter(r => r.shipping),'delivered'))
  expect(await food.evaluate(el => el.scrollWidth <= el.clientWidth + 1)).toBeTruthy()
})

test('compares overseas communities and separates monthly returns from residents on mobile', async ({ request,page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=USA&layers=1')).json()
  const byId = new Map(view.countries.map(country => [country.id,country]))
  const communities = byId.get('USA').progress.diaspora
  const awaiting = communities.filter(row => row.pendingReturns>0)
  expect(communities.length).toBeGreaterThan(12)
  expect(awaiting.length).toBeGreaterThan(0)
  await page.setViewportSize({width:320,height:568})
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await chooseAdditionalSection(page,'Development')
  await page.getByText('Diaspora and returns',{exact:true}).click()
  const panel = page.getByRole('region',{name:'Diaspora and returns'})
  const communitiesOnPage = panel.locator('.community')
  await expect(communitiesOnPage).toHaveCount(12)
  const total = (rows, field) => rows.reduce((sum,r) => sum + (r[field] ?? 0),0).toLocaleString('en')
  await expect(panel.getByRole('status')).toContainText('Living abroad · ' + total(communities,'residents'))
  await panel.getByRole('button',{name:'Next countries'}).click()
  await expect(panel.getByLabel('Page of countries')).toHaveValue('2')
  await panel.getByRole('button',{name:/Filters and sorting/}).click()
  await panel.getByLabel('Countries with recorded activity').selectOption('pendingReturns')
  await panel.getByLabel('Sort host countries by').selectOption('returned')
  await expect(panel.getByRole('status')).toContainText('Returns · ' + total(awaiting,'returned'))
  const first = awaiting.sort((a,b) => b.returned-a.returned || byId.get(a.host).name.localeCompare(byId.get(b.host).name,'en'))[0]
  const target = byId.get(first.host)
  await expect(communitiesOnPage.first().locator('summary')).toContainText(target.name)
  await panel.getByRole('searchbox').fill(first.host.toLowerCase())
  const group = communitiesOnPage.filter({hasText:target.name}).first()
  await group.locator('summary').click()
  await expect(group.locator('dl').first()).toContainText(first.residents.toLocaleString('en'))
  await expect(group.locator('dl').first()).toContainText(first.pendingReturns.toLocaleString('en'))
  await expect(group.locator('dl').last()).toContainText(first.returned.toLocaleString('en'))
  expect(await panel.evaluate(el => el.scrollWidth <= el.clientWidth+1)).toBeTruthy()
  await panel.getByRole('button',{name:'Reset filters'}).click()
  await expect(panel.getByRole('searchbox')).toHaveValue('')
  await expect(communitiesOnPage).toHaveCount(12)
})

test('groups food contracts on one port link and keeps homonymous ports distinguishable', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await (await request.get(world + '?territory=USA&layers=10')).json()
  const scope = new Set(view.countries.find(c => c.id === 'USA').regions.map(r => r.id))
  const {terminals,movements} = view.civilTransport
  const byId = new Map(terminals.map(t => [t.terminal.id, t.terminal]))
  const food = movements.filter(m => m.traffic === 'food' && scope.has(byId.get(m.fromTerminalId).regionId))
  const lanes = Object.values(Object.groupBy(food, m => m.fromTerminalId + ':' + m.toTerminalId))
  const grouped = lanes.sort((a,b) => b.length-a.length)[0]
  expect(grouped.length).toBeGreaterThan(1)
  const { fromTerminalId:port, toTerminalId:partner } = grouped[0]
  const outgoing = lanes.filter(lane => lane[0].fromTerminalId === port)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await chooseAdditionalSection(page, 'Terminals')
  const select = page.getByRole('combobox', { name:'Civil terminal', exact:true })
  await select.selectOption(port)
  const sameName = await select.locator('option').filter({ hasText:/^Portland/ }).allTextContents()
  expect(sameName.length).toBeGreaterThan(1)
  expect(new Set(sameName).size).toBe(sameName.length)
  const links = page.getByRole('region',{name:'Connected routes'})
  await links.getByLabel('Direction').selectOption('out')
  const traffic = links.getByLabel('Traffic type')
  const other = new Set(movements.filter(m => m.traffic !== 'food').flatMap(m => [m.fromTerminalId,m.toTerminalId]))
  if (other.has(port)) await traffic.selectOption('food')
  else await expect(traffic).toHaveCount(0)
  await expect(links.getByRole('status')).toContainText('Routes · ' + outgoing.length)
  await links.getByRole('searchbox').fill(byId.get(partner).name)
  const row = links.locator('tbody tr').filter({ hasText:byId.get(partner).name }).filter({hasText:'Records · ' + grouped.length}).first()
  const amount = key => grouped.reduce((sum,m) => sum + m[key],0).toLocaleString('en',{maximumFractionDigits:2})
  await expect(row.locator('td')).toContainText(amount('delivered') + ' / ' + amount('requested'))
  await row.locator('summary').click()
  await expect(row.locator('details[open] > div')).toHaveCount(grouped.length)
  await links.getByRole('button',{name:'Reset filters'}).click()
  await expect(links.getByRole('searchbox')).toHaveValue('')
  await expect(links.getByLabel('Direction')).toHaveValue('')
  const mixed = lanes.find(l => other.has(l[0].fromTerminalId))[0].fromTerminalId
  await select.selectOption(mixed)
  await links.getByLabel('Direction').selectOption('out')
  await traffic.selectOption('food')
  await expect(links.getByRole('status')).toContainText('Routes · ' + lanes.filter(l => l[0].fromTerminalId === mixed).length + ' / ')
  await links.getByRole('button',{name:'Reset filters'}).click()
  await expect(traffic).toHaveValue('')
})

test('shows airport transfers without creating regional airports', async ({ request, page }) => {
  test.setTimeout(100_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const response = await request.get(world + '?layers=10')
  expect(response.ok()).toBe(true)
  const snapshot = await response.json()
  const airports = snapshot.civilTransport.terminals.map(t => t.terminal).filter(t => t.mode === 'airport')
  expect(airports.some(a => a.id.startsWith('estimated-air-'))).toBe(false)
  const domestic = airports.filter(a => a.regionId.startsWith('CZ-'))
  expect(domestic.map(a => a.id).sort()).toEqual(['airport-brq', 'airport-prague-ruzyne'])
  const route = snapshot.passengerRoutes.find(r => r.flow.mode === 'air' && r.to.id === 'CZ-63' && r.flow.overnightTrips > 0)
  const airport = domestic.find(a => a.regionId === route.gateway.id)
  expect(route.gateway).toMatchObject({ longitude: airport.longitude, latitude: airport.latitude, name: airport.name })
  expect(route.flow.transfer.mode).toMatch(/^(road|rail)$/)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('CZE')
  await page.getByLabel('Explore region').selectOption('CZ-63')
  await chooseAdditionalSection(page, 'Tourism')
  const rows = page.getByRole('table', { name: 'Passenger routes' }).getByRole('row').filter({ hasText: airport.name })
  await expect(rows.first()).toContainText(/By (car|train) · \d+ km/)
  await chooseAdditionalSection(page, 'Terminals')
  const panel = page.getByRole('region', { name: 'Civil terminals' })
  await expect(panel.getByText('No civil port or airport in this territory.')).toBeVisible()
  const distances = await panel.locator('.nearby-link b').allTextContents()
  expect(distances).toHaveLength(domestic.length)
  expect(distances.map(s => Number.parseInt(s,10))).toEqual(distances.map(s => Number.parseInt(s,10)).sort((a,b)=>a-b))
  await panel.getByRole('button', { name: /Prague-Ruzyně/ }).click()
  await expect(panel.getByRole('columnheader', { name: 'Monthly capacity' })).toBeVisible()
  await page.locator('summary').filter({ hasText: 'Map layers' }).click()
  await page.getByRole('checkbox', { name: 'Infrastructure' }).check()
  await page.getByRole('combobox', { name: 'Find infrastructure' }).selectOption('airport-prague-ruzyne')
  const airportDetail = page.getByRole('region', { name: 'Infrastructure' })
  const prague = snapshot.civilTransport.terminals.find(t => t.terminal.id === 'airport-prague-ruzyne')
  const closed = new Date(snapshot.date + 'T00:00:00Z')
  closed.setUTCDate(0)
  const period = closed.toLocaleDateString('en', { month: 'long', year: 'numeric', timeZone: 'UTC' })
  await expect(airportDetail.getByText('Passenger traffic · ' + period)).toBeVisible()
  await expect(airportDetail.getByText('Passengers handled').locator('..')).toContainText(
    prague.activity.handled.passengers.toLocaleString('en'))
})

test('displays the opening pledge date without publishing a citation in diplomacy', async ({ page }) => {
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs', reduced: true })))
  await page.goto('/')
  const country = page.getByLabel('Vybrat stát', { exact: true })
  const status = page.getByRole('region', { name: 'Mezinárodní postavení', exact: true })
  for (const [id, on, date] of [['CHN', '1995-04-05', '5. dubna 1995'], ['IND', '1998-08-04', '4. srpna 1998']]) {
    await country.selectOption(id)
    await page.locator('.territory-navigation').getByRole('button', { name: 'Diplomacie' }).click()
    const row = status.getByText('Výchozí závazek nepoužít jaderné zbraně jako první', { exact: true }).locator('..')
    await expect(row.locator('time')).toHaveAttribute('datetime', on)
    await expect(row.locator('dd')).toHaveText(date)
    await expect(row.locator('[title], [aria-label]')).toHaveCount(0)
    await expectNoDataSources(status)
  }
})

test('keeps historical diplomacy details without document references', async ({ request, page }) => {
  test.setTimeout(120_000)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2001-01-01')
  await useBasemapOnly(page)
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('PAN')
  await page.getByRole('button', { name: 'Diplomacy', exact: true }).click()
  const history = page.locator('details').filter({ has: page.getByText('Historical events', { exact: true }) })
  await history.getByText('Historical events', { exact: true }).click()
  await expect(history.getByText('The Panama Canal treaties concluded the withdrawal of United States forces and transferred the remaining former military property.')).toBeVisible()
  await expect(history).not.toContainText('GAO-01-32')
  await expectNoDataSources(history)
  const autonomous = await (await request.get('/api/v1/worlds/world-2000/security?territory=LTU&date=2001-01-01')).json()
  expect(autonomous.periodEvidence).toEqual([])
  await country.selectOption('LTU')
  await expect(history).toHaveCount(0)
  await expect(page.getByText('The WTO General Council approved the accession of Lithuania.')).toHaveCount(0)
})

test('does not replay the historical harvest failure in autonomous archives', async ({ request }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  const archive = '2001-01-01'
  await advanceUntil(request, world, archive)
  const harvest = await request.get(world + '/event', {
    params: { eventId: '2000-09-01/harvest_shortfall/SVK', date: archive },
  })
  expect(harvest.status()).toBe(404)
})

test('shows monetary lending and treasury equity with dated Czech bank records', async ({ request, page }) => {
  test.setTimeout(120_000)
  const laboratory = '/api/v1/worlds/m4-laboratory'
  const world = '/api/v1/worlds/world-2000'
  const country = async (url, territory, date) => {
    const response = await request.get(url, { params: date ? { territory, date } : { territory } })
    expect(response.ok()).toBeTruthy()
    return (await response.json()).countries.find(item => item.id === territory)
  }
  await advanceUntil(request, world, '2001-01-01')
  expect((await country(world, 'CZE', '2000-01-01')).bankingEvidence).toEqual([])
  const czech = await country(world, 'CZE', '2001-01-01')
  expect(czech.bankingEvidence).toEqual(expect.arrayContaining([
    expect.objectContaining({ on: '2000-06-14', title: 'Deposit run intensifies' }),
    expect.objectContaining({ on: '2000-06-16', title: 'First emergency liquidity loan' }),
    expect.objectContaining({ on: '2000-06-19', title: 'Second emergency liquidity loan' }),
    expect.objectContaining({ on: '2000-06-23', title: 'State guarantees specified indemnity losses' }),
  ]))

  await advanceUntil(request, laboratory, '2000-10-01')
  const relief = await country(laboratory, 'ARV')
  expect(relief.banking.flows.intervention.liquidityDrawn).toBeGreaterThan(0)
  expect(relief.authorityFacility.accounts.loansToBanks).toBe(relief.banking.balance.centralBankBorrowing)
  expect(relief.budget.publicBankEquityCost).toBe(0)

  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  const history = page.getByText('Banking events', { exact: true }).locator('..')
  await history.getByText('Banking events', { exact: true }).click()
  await expect(history.getByText(/CZK 7,352 million/)).toBeVisible()
  await expectNoDataSources(history)
  await page.getByRole('button', { name: 'Close details' }).click()
  await page.getByRole('combobox', { name: 'Scenario', exact: true }).selectOption('m4-laboratory')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('ARV')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(page.getByRole('region', { name: 'Monetary authority liquidity facility' })).toBeVisible()
  const banking = page.getByRole('region', { name: 'Banking sector' })
  await expect(banking.getByText('Central bank loans outstanding', { exact: true })).toBeVisible()

  await advanceUntil(request, laboratory, '2000-12-01')
  const recap = await country(laboratory, 'ARV')
  expect(recap.budget.publicBankEquityCost).toBeGreaterThan(0)
  expect(recap.banking.flows.intervention.publicEquityPurchase).toBe(recap.budget.bankEquityPurchase)
  await expect(page.getByRole('region', { name: 'National budget accounts' })
    .getByText('Public bank equity at cost', { exact: true })).toBeVisible()
})

test('shows settled pensions, maintenance and household energy in World 2000', async ({ request, page }) => {
  const world = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(world)).json()
  if (opening.date < '2000-02-01') {
    const response = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(response.ok()).toBeTruthy()
  }
  const settled = await (await request.get(world, { params: { territory: 'CZE' } })).json()
  const czechia = settled.countries.find(item => item.id === 'CZE')
  expect(czechia.budget.pensions.payments).toBeGreaterThan(0)
  expect(czechia.budget.transfers).toBeGreaterThanOrEqual(czechia.budget.pensions.payments)
  expect(czechia.budget.publicMaintenance).toBeGreaterThan(0)
  expect(czechia.energy.household.demand).toBeGreaterThan(0)

  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Economy', exact: true }).click()
  await expect(page.getByRole('region', { name: 'National budget accounts' })
    .getByText('Old-age pensions within transfers', { exact: true })).toBeVisible()
  await expect(page.getByRole('region', { name: 'Public maintenance' }).getByText(/Prague schools/)).toBeVisible()
  await chooseAdditionalSection(page, 'Energy')
  await expect(page.getByLabel('Energy balance').getByText('Household energy supplied', { exact: true })).toBeVisible()
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('CZ-10')
  await chooseAdditionalSection(page, 'Energy')
  await expect(page.getByLabel('Energy balance').getByText('Household energy demand', { exact: true })).toBeVisible()

  const snapshot = await (await request.get(world, { params: { territory: 'US-AK' } })).json()
  const usa = snapshot.countries.find(item => item.id === 'USA')
  const alaska = usa.regions.find(item => item.id === 'US-AK')
  expect(alaska.accounts.domesticEnergyNet).toBeLessThan(0)
  expect(usa.energy.exports).toBeCloseTo(usa.regions.reduce((sum, item) => sum + item.energyExports, 0), 8)
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('USA')
  await page.getByRole('combobox', { name: 'Explore region' }).selectOption('US-AK')
  await chooseAdditionalSection(page, 'Energy')
  await expect(page.getByLabel('Energy balance').getByText('Sent to other regions', { exact: true })).toBeVisible()
})

test('World 2000 opens the fleet for the clicked country and area in Czech', async ({ page, request }) => {
  test.setTimeout(60_000)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs', reduced: true })))
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.goto('/')
  await page.getByLabel('Uložený stav').selectOption('2000-01-01')
  await page.getByRole('combobox', { name: 'Vybrat stát' }).selectOption('AUS')
  await page.getByRole('button', { name: 'Ukázat na mapě' }).click()
  const marker = page.locator('[data-naval-country="AUS"]').first()
  await expect(marker).toBeVisible()
  const region = await marker.getAttribute('data-naval-region')
  const endpoint = '/api/v1/worlds/world-2000/armies/AUS/' + encodeURIComponent(region) + '?date=2000-01-01'
  const area = await (await request.get(endpoint)).json()
  const local = area.units.filter(item => item.branch === 'Navy').reduce((n, item) => n + item.personnel, 0)
  expect(local).toBeGreaterThan(0)
  await Promise.all([
    page.waitForResponse(response => response.url().endsWith(endpoint) && response.ok()),
    marker.click(),
  ])
  const regionName = area.region === 'New South Wales' ? 'Nový Jižní Wales' : area.region
  const panel = page.getByRole('complementary', { name: 'Flotila · ' + regionName })
  await expect(panel.getByRole('heading', { name: 'Austrálie', exact: true })).toBeVisible()
  await expect(panel.getByRole('button', { name: 'Celostátní přehled armády' })).toBeVisible()
  await expect(panel.locator('dl > div').filter({ hasText: 'Personál námořnictva' }).getByRole('definition'))
    .toHaveText(local.toLocaleString('cs'))
  await expect(panel.getByRole('table', { name: 'Námořní formace' })).toBeVisible()
  await expect(panel.getByText('Palubní letadla')).toHaveCount(0)
  const ships = panel.getByRole('region', { name: 'Vybavení flotily' })
  await expect(ships.getByRole('table', { name: 'Přehled vybavení' })).toBeVisible()
  await expect(ships.getByRole('columnheader', { name: 'Technologický výkon' }).first()).toBeVisible()
  await expect(ships.getByRole('rowheader').first().locator('svg')).toBeVisible()
  await expect(panel.getByLabel('Armáda podle státu')).toHaveCount(0)
  await page.setViewportSize({ width: 390, height: 780 })
  const mobile = page.getByRole('dialog', { name: 'Flotila · ' + regionName })
  await expect(mobile.getByRole('button', { name: 'Zavřít detail flotily' })).toBeFocused()
  await expect.poll(() => mobile.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await expect.poll(() => mobile.locator('.equipment-inventory').evaluate(el => el.scrollWidth <= el.parentElement.clientWidth + 1)).toBe(true)
  await expect(mobile.getByRole('columnheader', { name: 'Množství' })).toHaveCSS('white-space', 'nowrap')
  await mobile.getByRole('button', { name: 'Zavřít detail flotily' }).click()
  await expect(page.getByRole('button', { name: 'Zavřít podrobnosti' })).toBeFocused()
})

test('loads equal-area sea regions and rejects manual transfers', async ({ page, request }) => {
  const world = '/api/v1/worlds/world-2000'
  const network = JSON.parse(await readFile(new URL('../../data/catalogs/formation-network-2000.json', import.meta.url), 'utf8'))
  const marine = new Set(network.seaRegions.map(region => region.id))
  const snapshot = await (await request.get(world)).json()
  const sectorCenters = new Set(network.seaRegions.map(r => [r.longitude, r.latitude].join(',')))
  for (const id of network.ports) {
    const cell = network.coastalCells[id]
    expect(sectorCenters.has([cell.longitude, cell.latitude].join(','))).toBe(false)
  }
  const opening = await (await request.get(world + '?date=2000-01-01')).json()
  const summaries = opening.militaryMarkers.filter(item => item.national && item.service === 'Navy')
  expect(summaries.length).toBeGreaterThan(0)
  for (const item of summaries) {
    expect(item.personnel).toBeGreaterThan(0)
    const cell = network.coastalCells[item.territory.id]
    expect(cell).toBeDefined()
    expect(item.territory).toMatchObject(cell)
  }
  const carriers = summaries.filter(item => item.aircraftCarriers > 0)
  expect(carriers.length).toBeGreaterThan(0)
  const owner = carriers[0].countryId
  const profile = await (await request.get(world + '/security?territory=' + owner + '&date=2000-01-01')).json()
  const local = summaries.filter(item => item.countryId === owner)
  expect(profile.carrierAirGroups).toHaveLength(local.reduce((sum, item) => sum + item.aircraftCarriers, 0))
  for (const marker of local.filter(item => item.aircraftCarriers > 0)) {
    const area = await (await request.get(world + '/armies/' + owner + '/' + marker.territory.id + '?date=2000-01-01')).json()
    expect(area.carrierAirGroups).toHaveLength(marker.aircraftCarriers)
    expect(area.carrierAirGroups).toEqual(profile.carrierAirGroups.filter(group => group.regionId === marker.territory.id))
    for (const group of area.carrierAirGroups) {
      expect(group.aboard).toBe(group.fighters)
      expect(group.flight).toBeNull()
    }
  }
  expect(local.reduce((sum, item) => sum + item.aircraftCarriers, 0)).toEqual(
    profile.equipment.filter(item => item.category === 'AircraftCarriers').reduce((sum, item) => sum + item.count, 0))
  expect(profile.navalPositions.reduce((sum, row) => sum + row.personnel, 0)).toEqual(
    local.reduce((sum, item) => sum + item.personnel, 0))
  const australian = snapshot.militaryMarkers.filter(item => item.countryId === 'AUS' && !item.national && item.personnel > 0)
  let harbor, fleet, destination
  for (const marker of australian) {
    const crossing = network.links.find(link => link.from === marker.territory.id && marine.has(link.to))
    if (!crossing) continue
    const roster = await (await request.get(`${world}/armies/AUS/${marker.territory.id}`)).json()
    const naval = roster.formations.find(item => item.branch === 'Navy' && !item.movement && !item.mission)
    if (!naval) continue
    harbor = roster
    fleet = naval
    destination = crossing.to
    break
  }
  expect(fleet).toBeTruthy()

  await page.goto('/')
  await page.locator('.map-layers > summary').click()
  const layer = page.waitForResponse(response => response.url().endsWith('/sea-regions') && response.ok(), { timeout: 20_000 })
  await page.getByLabel('Sea regions', { exact: true }).check()
  const { features } = await (await layer).json()
  expect(features).toHaveLength(network.seaRegions.length)
  expect(features.filter(f => f.properties.name.startsWith('Caspian Sea '))).toHaveLength(8)
  const lakes = features.filter(f => f.properties.lake)
  expect(lakes).toHaveLength(5)
  for (const lake of lakes) {
    expect(lake.geometry.coordinates[0].length).toBeGreaterThan(5)
    expect(lake.properties.areaKm2).toBeGreaterThan(15_000)
  }
  for (const port of network.inlandPorts) {
    const roster = summaries.filter(item => item.territory.id === port)
    expect(roster).toHaveLength(1)
    expect(roster[0].aircraftCarriers ?? 0).toBe(0)
    expect(roster[0].submarines ?? 0).toBe(0)
  }
  const target = features.find(item => item.properties.id === destination)
  expect(target.properties.areaKm2).toBeCloseTo(features[0].properties.areaKm2, 6)

  for (const kind of ['fleet-transfer', 'army-move']) {
    const order = await postCommand(request, world, { id: randomUUID(), kind, army: {
      countryId: 'AUS', formationId: fleet.id, expectedRevision: harbor.revision, destinationRegionId: destination,
    } })
    expect(order.status()).toBe(400)
  }
  const station = await (await request.get(`${world}/armies/AUS/${harbor.regionId}`)).json()
  expect(station.formations).toContainEqual(expect.objectContaining({ id: fleet.id, movement: null, personnel: fleet.personnel }))
})

test('filters and pages a full edition by section, date and priority on a phone', async ({ request, page }) => {
  test.setTimeout(180_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-03-01')
  await useBasemapOnly(page)
  await page.setViewportSize({ width:320, height:568 })
  await page.goto('/')
  const modal = page.getByRole('dialog', { name:'World journal' })
  const load = async action => {
    const [response] = await Promise.all([
      page.waitForResponse(r => new URL(r.url()).pathname === world + '/journal'),
      action(),
    ])
    expect(response.ok()).toBe(true)
    return response.json()
  }
  const issue = await load(() => page.getByRole('button', { name:'Journal', exact:true }).click())
  expect(issue.sections.reduce((sum,s) => sum + s.count, 0)).toBe(issue.total)
  const largest = issue.sections[0]
  expect(largest.count).toBeGreaterThan(2 * issue.pageSize)
  const section = modal.getByLabel('News section')
  const first = await load(() => section.selectOption(largest.name))
  expect(first.total).toBe(largest.count)
  await expect(section.locator('option')).toHaveCount(issue.sections.length + 1)
  const jump = modal.getByLabel('Edition page')
  await expect(jump).toHaveValue('1')
  const third = await load(async () => { await jump.fill('3'); await jump.press('Enter') })
  await expect(jump).toHaveValue('3')
  expect(third.items.length).toBeGreaterThan(0)
  expect(third.items.every(e => first.items.every(f => f.id !== e.id))).toBe(true)
  await load(() => modal.getByRole('button', {name:'Previous page', exact:true}).click())
  await expect(jump).toHaveValue('2')
  await modal.getByRole('button', {name:'Filters', exact:true}).click()
  const byDate = await load(() => modal.getByLabel('Story order').selectOption('true'))
  await expect(jump).toHaveValue('1')
  const dates = byDate.items.map(e => e.date)
  expect(dates).toEqual([...dates].sort().reverse())
  expect(byDate.total).toBe(largest.count)
  const date = modal.locator('input[type=date]')
  await expect(date).toHaveAttribute('max',issue.date)
  const older = await load(() => date.fill('2000-01-01'))
  expect(older.through).toBe('2000-01-01')
  expect(older.items.every(e => e.date <= older.through)).toBe(true)
  await page.setViewportSize({ width:740, height:346 })
  const reset = await load(() => modal.getByRole('button',{name:'Reset filters'}).click())
  expect(reset.items.map(e => e.id)).toEqual(issue.items.map(e => e.id))
  await expect(section).toHaveValue('')
  await expect(date).toHaveValue(issue.date)
  expect(await modal.locator('.issue-tools').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  const journal = world + '/journal?country=CZE&date=2000-01-01&newest=true&section='
  expect((await request.get(journal + largest.name + '&through=2000-03-01')).status()).toBe(400)
  expect((await request.get(journal + 'a'.repeat(61))).status()).toBe(400)
})

test('reads the journal and compares monthly results without exposing later history', async ({ request, page }) => {
  test.setTimeout(90_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-03-01')
  const endpoint = world + '/journal?country=CZE&partner=SVK'
  const historical = await (await request.get(endpoint + '&date=2000-01-01')).json()
  expect(historical.primary.history).toEqual([])
  expect(historical.comparison.history).toEqual([])
  expect((await request.get(endpoint + '&date=2000-01-01&through=2000-02-01')).status()).toBe(400)
  const edition = await (await request.get(endpoint + '&local=true&days=31')).json()
  expect(edition.primary.history.length).toBeGreaterThanOrEqual(2)
  expect(edition.items.every(e => e.countryId === 'CZE' || e.partnerCountryId === 'CZE')).toBe(true)
  expect(edition.primary.report.workingAge).toBeGreaterThan(0)
  const watched = await (await request.get(endpoint + '&watched=CZE&days=31')).json()
  expect(watched.total).toBe(edition.total)
  expect(watched.items.map(e => e.id)).toEqual(edition.items.map(e => e.id))
  const major = await (await request.get(endpoint + '&major=true&days=31')).json()
  expect(major.total).toBeGreaterThan(0)
  expect(major.items.every(e => e.priority >= 3)).toBe(true)
  expect((await (await request.get(endpoint + '&conflicts=unknown')).json()).total).toBe(0)
  await useBasemapOnly(page)
  await page.goto('/')
  const modal = page.getByRole('dialog', { name: 'World journal' })
  async function loadEdition(action, partner = null) {
    const [response] = await Promise.all([
      page.waitForResponse(response => {
        const url = new URL(response.url())
        return url.pathname === world + '/journal' && url.searchParams.get('partner') === partner
      }),
      action(),
    ])
    expect(response.ok()).toBe(true)
    return response.json()
  }
  const stories = await loadEdition(() => page.getByRole('button', { name: 'Journal', exact: true }).click())
  await expect(modal.getByText(`${stories.total} stories ·`)).toBeVisible({ timeout: 15_000 })
  await modal.getByLabel('Main country').selectOption('CZE')
  const bookmarks = modal.locator('.edition-stories .clip').first()
  await bookmarks.click()
  await expect(bookmarks).toHaveAttribute('aria-pressed','true')
  await modal.getByRole('button', {name: 'Saved · 1'}).click()
  await expect(modal.locator('.edition-stories .clip')).toHaveCount(1)
  await bookmarks.click()
  await expect(modal.locator('.edition-stories .clip')).toHaveCount(0)
  await modal.getByRole('button', { name: 'Compare & trends' }).click()
  await modal.getByLabel('Overlay indicator').selectOption('births')
  await expect(modal.locator('.chart .series-key strong')).toHaveCount(2)
  await modal.getByRole('button',{name:'Full screen'}).click()
  await expect(modal.locator('.chart-wide')).toBeVisible()
  const expanded = page.locator('.plot-overlay[open]')
  await expect(expanded.getByRole('button',{name:'Restore'})).toBeFocused()
  await expect(expanded.locator('.line-keys small').first()).toContainText('% since')
  await page.keyboard.press('Tab')
  await expect(expanded.getByRole('button',{name:'↓ PNG'})).toBeFocused()
  await page.keyboard.press('Escape')
  await expect(modal.locator('.chart-wide')).toHaveCount(0)
  await expect(modal.getByRole('button',{name:'Full screen'})).toBeFocused()
  await expect(modal).toBeVisible()
  const pair = await loadEdition(() => modal.getByLabel('Compare with').selectOption('SVK'), 'SVK')
  expect([pair.primary.id, pair.comparison.id]).toEqual(['CZE', 'SVK'])
  await expect(modal.getByRole('heading', { name: 'Slovakia' })).toBeVisible({ timeout: 15_000 })
  await expect(modal.locator('svg path[fill="none"]')).toHaveCount(2)
  await expect(modal.getByLabel('First value = 100')).not.toBeChecked()
  const history = pair.primary.history
  const difference = history.at(-1).population - history[0].population
  await expect(modal.locator('.line-keys small').first()).toContainText(
    difference.toLocaleString('en',{ signDisplay:'exceptZero', maximumFractionDigits:2 }) + ' since')
  await expect(modal.locator('.plot-area i')).toHaveCount(2)
  await modal.getByLabel('Chart metric').selectOption('support')
  await expect(modal.locator('.line-keys small').first()).toContainText(' pp since')
  await modal.getByRole('button',{name:'Earlier value'}).click()
  await expect(modal.locator('.series-key time')).toHaveAttribute('datetime', history.at(-2).published)
  await modal.getByRole('button',{name:'Later value'}).click()
  await expect(modal.locator('.series-key time')).toHaveAttribute('datetime', history.at(-1).published)
  const fullSeries = page.waitForResponse(r => r.url().includes('/journal?') && r.url().includes('fullHistory=true'))
  await modal.getByLabel('Chart period').selectOption({ label:'All history' })
  expect((await fullSeries).ok()).toBe(true)
  await modal.getByLabel('Chart metric').selectOption('births')
  const period = modal.getByRole('slider', { name: 'Chart date' })
  await modal.locator('.chart svg').click({ position: { x: 10, y: 15 } })
  await expect(period).toHaveValue('0')
  await expect(modal.locator('.series-key time')).toHaveAttribute('datetime', edition.primary.history[0].published)
  await period.press('End')
  await expect(modal.locator('.series-key time')).toHaveAttribute('datetime', edition.primary.history.at(-1).published)
  await modal.getByText('Monthly data by publication date').click()
  await expect(modal.locator('tbody tr')).toHaveCount(edition.primary.history.length)
  await page.setViewportSize({ width: 320, height: 640 })
  await modal.evaluate(el => el.scrollTo(0,0))
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await expect(modal.locator('.plot-area')).toBeInViewport({ratio:0.65})
  await expect(modal.getByLabel('First value = 100')).toBeHidden()
  await modal.locator('.plot-toggle').click()
  await expect(modal.getByLabel('First value = 100')).toBeVisible()
  await page.keyboard.press('Escape')
  await expect(modal).not.toBeVisible()
})

test('compares five countries and exports the chart without leaking later editions', async ({ request, page }) => {
  test.setTimeout(90_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-03-01')
  const endpoint = world + '/journal?country=CZE&partner=SVK'
  const peers = await (await request.get(endpoint + '&date=2000-01-01&extra=USA,JPN,PLW&milestones=true')).json()
  expect(peers.peers.map(c => c.id)).toEqual(['USA','JPN','PLW'])
  expect(peers.peers.every(c => c.history.length === 0)).toBe(true)
  expect(peers.milestones.every(e => e.date <= '2000-01-01')).toBe(true)
  expect((await request.get(endpoint + '&extra=USA,JPN,PLW,BRA')).status()).toBe(400)
  expect((await request.get(endpoint + '&extra=SVK')).status()).toBe(400)
  expect((await request.get(endpoint + '&date=2000-01-01&since=2000-01-02')).status()).toBe(400)
  const foreign=await (await request.get(endpoint + '&abroad=true&since=2000-02-01')).json()
  expect(foreign.items.length).toBeGreaterThan(0)
  expect(foreign.items.every(e=>e.countryId!=='CZE' && e.partnerCountryId!=='CZE' && e.date>='2000-02-01')).toBe(true)
  const topic=await (await request.get(endpoint + '&since=2000-02-01&topic='+encodeURIComponent(foreign.items[0].type))).json()
  expect(topic.items.every(e=>e.type===foreign.items[0].type)).toBe(true)
  await useBasemapOnly(page)
  await page.goto('/')
  const modal = page.getByRole('dialog', { name: 'World journal' })
  await page.getByRole('button', { name: 'Journal', exact: true }).click()
  await modal.getByLabel('Main country').selectOption('CZE')
  await modal.getByRole('button', { name: 'Compare & trends' }).click()
  await modal.getByLabel('Compare with').selectOption('SVK')
  await modal.getByLabel('Chart metric').selectOption('births')
  for (const id of ['JPN', 'USA', 'PLW']) await modal.getByLabel('Add country', { exact: true }).selectOption(id)
  await expect(modal.locator('.chart .series-key strong')).toHaveCount(5)
  const [file] = await Promise.all([page.waitForEvent('download'), modal.getByRole('button', { name: '↓ PNG' }).click()])
  expect(file.suggestedFilename()).toMatch(/\.png$/)
  const png = await readFile(await file.path())
  expect(png.toString('ascii', 1, 4)).toBe('PNG')
  expect(png.readUInt32BE(16)).toBeGreaterThan(1000)
  await page.setViewportSize({ width: 320, height: 640 })
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
})

test('compares countries and traces decisions only up to the selected date', async ({ request, page }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(world + '/rankings?date=2000-01-01')).json()
  expect(opening.rows).toHaveLength(198)
  expect(opening.rows.every(c => !c.history.length && c.annualGdp == null && c.growth == null)).toBe(true)
  expect(opening.rows.find(c => c.id === 'CZE').urban).toBeCloseTo(.740038, 5)
  // The opening diplomatic review is staggered. A proposal alone has no previous round to trace.
  await advanceUntil(request, world, '2000-03-01')
  const edition = async () => (await (await request.get(world + '/journal?country=CZE')).json()).primary.report.society
  let report = await edition()
  for (let month = 0; month < 6 && (report.talks?.round ?? 0) < 2; month++) {
    const next = await postCommand(request, world, { id: randomUUID(), kind: 'month' })
    expect(next.ok()).toBe(true)
    report = await edition()
  }
  expect(report.talks?.round).toBeGreaterThanOrEqual(2)
  const live = await (await request.get(world + '/rankings')).json()
  const china = (await (await request.get(world + '?territory=CHN')).json()).countries.find(c => c.id === 'CHN')
  expect(live.rows.find(c => c.id === 'CHN').regime).toBe(china.politics.order.level)
  expect(china.politics.order.authority).toBe('Single-party state')
  const cz = live.rows.find(c => c.id === 'CZE')
  expect(cz.perCapita).toBeCloseTo(cz.gdp * 1e6 / cz.population, 4)
  expect(cz.gdp).toBeCloseTo(cz.history.at(-1).nominalOutputUsd * 12, 4)
  expect(cz.history.every(v => v.published <= live.date)).toBe(true)
  expect(cz.sectors.industry).toBeGreaterThan(0)
  expect(cz.sectors.services).toBeGreaterThan(0)
  const region = await (await request.get(world + '?territory=CZ-20')).json()
  const community = region.countries.find(c => c.id === 'CZE').regions.find(r => r.id === 'CZ-20').community
  expect(community.urban).toBeGreaterThan(0)
  expect(community.localBudget).toBeGreaterThanOrEqual(0)
  expect(community.productivity).toBeUndefined()
  expect(report.strata).toHaveLength(3)
  expect(report.enterpriseInvestment).toBeUndefined()
  const trace = world + '/causes?eventId=' + encodeURIComponent(report.talks.eventId)
  const chain = await (await request.get(trace)).json()
  expect(chain.links.length).toBeGreaterThanOrEqual(2)
  expect(chain.links.at(-1).causeId).toBe(chain.links.at(-2).id)
  expect((await request.get(trace + '&date=2000-01-01')).status()).toBe(404)
  expect((await request.get(world + '/chronicle?year=2001&date=2000-01-01')).status()).toBe(400)

  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('button', { name: 'Rankings', exact: true }).click()
  const modal = page.getByRole('dialog', { name: 'World journal' })
  const table = modal.getByRole('table', { name: 'Country rankings' })
  await expect(table).toHaveAttribute('aria-rowcount', '199')
  expect(await table.locator('tbody tr').count()).toBeLessThan(45)
  await modal.getByLabel('Rank by').selectOption('population')
  await expect(table.locator('tbody tr').first()).toContainText('China')
  await modal.getByLabel('Sort ascending').click()
  await table.evaluate(el => { el.parentElement.scrollTop = el.parentElement.scrollHeight })
  await expect(table.locator('tr[aria-rowindex="199"]')).toContainText('China')
  const showAll = modal.getByLabel('Show all rows')
  const rows = table.locator('tbody tr')
  await showAll.check()
  await expect(rows).toHaveCount(198)
  await expect(table.locator('tr[aria-rowindex="199"]')).toContainText('China')
  await showAll.uncheck()
  await expect.poll(() => rows.count()).toBeLessThan(45)
  await expect(table).toHaveAttribute('aria-rowcount', '199')
  const search = modal.getByLabel('Find a ranked country')
  await search.fill('CZE')
  await modal.getByLabel('Compare Czechia').check()
  await search.fill('SVK')
  await modal.getByLabel('Compare Slovakia').check()
  const csv = page.waitForEvent('download')
  await modal.getByRole('button', { name: 'Export CSV' }).click()
  const lines = (await readFile(await (await csv).path(), 'utf8')).split('\r\n')
  expect(lines).toHaveLength(2)
  expect(lines[1]).toContain(',SVK,')
  const history = modal.getByLabel('Ranking date')
  const first = cz.history[0].published
  await history.selectOption(first)
  await expect(modal.getByRole('button', { name: 'Map this indicator' })).toBeDisabled()
  const pastCsv = page.waitForEvent('download')
  await modal.getByRole('button', { name: 'Export CSV' }).click()
  const past = (await readFile(await (await pastCsv).path(), 'utf8')).split('\r\n')
  expect(past[0]).not.toContain('Inflation')
  expect(past[1]).toContain(',' + first + ',')
  await history.selectOption('')
  await modal.getByRole('button', { name: 'Compare selected' }).click()
  const selected = modal.getByRole('table', { name: 'Selected countries' })
  await expect(selected.getByRole('rowheader', { name: /^GDP millions/ })).toBeVisible()
  await expect(selected.locator('tbody tr').first().getByText(/World #/)).toHaveCount(2)
  await page.setViewportSize({ width: 320, height: 640 })
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await modal.getByRole('button', { name: 'Compare trends' }).click()
  await expect(modal.locator('svg path[fill="none"]')).toHaveCount(2)
  await modal.getByRole('button', { name: 'Society', exact: true }).click()
  await modal.getByRole('button', { name: 'Negotiation history' }).click()
  await expect(modal.getByLabel('Chain of events').locator('article')).toHaveCount(chain.links.length)
  await modal.getByRole('button', { name: 'Chronicle', exact: true }).click()
  await expect(modal.getByLabel('World chronicle').locator('article').first()).toBeVisible()
})

test('shows settled Israeli regional pressure and civil relations on mobile', async ({ request, page }) => {
  test.setTimeout(120000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const edition = await (await request.get(world + '/journal?country=ISR')).json()
  const society = edition.primary.report.society
  expect(society.civic.relations.find(t => t.partner === 'JOR').accord).toBe(true)
  expect(society.civic.relations.some(t => t.partner === 'PSX')).toBe(true)
  const local = await (await request.get(world + '?territory=IL-HA')).json()
  const haifa = local.countries.find(c => c.id === 'ISR').regions.find(r => r.id === 'IL-HA')
  expect(haifa.community.resilience.groundwater).toBeGreaterThan(0)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('button', { name: 'Journal', exact: true }).click()
  const modal = page.getByRole('dialog', { name: 'World journal' })
  await modal.getByLabel('Main country').selectOption('ISR')
  await modal.getByRole('button', { name: 'Society', exact: true }).click()
  await page.setViewportSize({ width: 360, height: 740 })
  await modal.getByText('Regional pressure and foreign links', { exact: true }).click()
  await expect(modal.getByText('Travel confidence loss', { exact: true })).toBeVisible()
  await expect(modal.getByText('Jordan', { exact: true }).filter({ visible: true }).first()).toBeVisible()
  await expect.poll(() => modal.evaluate(el => el.scrollWidth <= el.clientWidth)).toBe(true)
  await expectNoDataSources(modal)
})

test('opens monthly port books and autonomous fleet histories in World 2000', async ({ request, page }) => {
  test.setTimeout(100000)
  const url = '/api/v1/worlds/world-2000'
  const first = await (await request.get(url + '?date=2000-01-01')).json()
  expect(first.civilTransport.maritime).toBeFalsy()
  const settled = await postCommand(request, url, { id: randomUUID(), kind: 'month' })
  expect(settled.ok()).toBe(true)
  const data = await (await request.get(url + '?territory=USA')).json()
  const ledger = data.civilTransport.maritime
  const map = await (await request.get(url)).json()
  expect(map.civilTransport.maritime.shipments).toHaveLength(0)
  expect(ledger.shipments.length).toBeGreaterThan(0)
  expect(ledger.passages).toHaveLength(8)
  const port = ledger.ports.find(p=>p.countryId==='USA' && p.handled>0)
  expect(port).toBeTruthy()
  await useBasemapOnly(page)
  await page.goto('/')
  const countries = page.getByRole('combobox', { name:'Explore country' })
  await countries.selectOption('USA')
  await chooseAdditionalSection(page, 'Terminals')
  await page.getByRole('combobox', { name:'Civil terminal' }).selectOption(port.terminalId)
  const panel = page.getByRole('region', { name:'Port activity' })
  await expect(panel).toBeVisible()
  // A prior month's arrival retains the original itinerary but consumes no
  // new passage capacity. Only positive slots contribute to this month's loads.
  const passages = new Set(ledger.shipments
    .filter(s => s.slots > 0 && (s.from === port.terminalId || s.to === port.terminalId))
    .flatMap(s => s.via))
  if (passages.size) {
    const local = panel.locator('details').filter({ hasText: 'Passages used by this port' })
    await local.locator('summary').click()
    expect((await local.locator('b').allTextContents()).sort()).toEqual([...passages].sort())
  } else await expect(panel.getByText('No shipments used a recorded passage this month.')).toBeVisible()
  await panel.getByText('Global passage traffic').click()
  await expect(panel.getByText(/^Suez ·/)).toBeVisible()
  await panel.locator('summary').filter({ hasText:'Sea freight' }).click()
  await expect(panel.locator('article').first()).toBeVisible()
  await chooseAdditionalSection(page, 'Military')
  const books = page.getByRole('region',{name:'Fleet accounts'})
  await expect(books.getByText('Monthly naval budget')).toBeVisible()
  const history = books.locator('details').filter({ has: page.getByText(/^Fleet 1 ·/) })
  await history.locator('summary').click()
  await expect(history.getByRole('columnheader', { name: 'Month' })).toBeVisible()
  await expect(history.locator('tbody tr').first().locator('th')).toHaveText(ledger.month.slice(0, 7))
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>books.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows complete naval staffing, searchable fleets and keyboard access to hidden columns', async ({page,request})=>{
  test.setTimeout(120_000)
  const url='/api/v1/worlds/world-2000'
  await useBasemapOnly(page)
  await advanceUntil(request,url,'2000-02-01')
  const profile=await (await request.get(url+'/security?territory=USA&view=military')).json()
  const fleet=profile.defense.navy.fleets
  expect(fleet.length).toBeGreaterThan(12)
  await page.setViewportSize({width:320,height:640})
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('USA')
  await chooseAdditionalSection(page,'Military')
  const books=page.getByRole('region',{name:'Fleet accounts'})
  const personnel=books.getByRole('table',{name:'Naval personnel by location'})
  await expect(personnel.locator('tbody tr')).toHaveCount(profile.navalPositions.length)
  await expect.poll(()=>personnel.evaluate(el=>el.scrollWidth-el.parentElement.clientWidth)).toBeLessThanOrEqual(1)
  await expect(personnel.locator('tbody tr td:last-child').first()).toHaveText(new Intl.NumberFormat('en').format(profile.navalPositions[0].personnel))
  const register=books.locator('.fleet-register')
  await expect(register.locator('details')).toHaveCount(12)
  await expect(register.locator('table')).toHaveCount(0)
  await register.getByRole('button',{name:'Next fleets'}).click()
  await expect(register.locator('summary').first()).toContainText('Fleet 13 ·')
  const search=register.getByLabel('Search fleets')
  await search.fill(fleet[0].id)
  const row=register.locator('details').filter({hasText:/Fleet 1 ·/})
  await expect(row.locator('summary')).not.toContainText(fleet[0].home)
  await row.locator('summary').click()
  const viewport=row.getByRole('region',{name:'Fleet history · Fleet 1',exact:true})
  const first=viewport.getByRole('columnheader',{name:'Month'})
  const last=viewport.getByRole('columnheader',{name:'Spending'})
  await expect(viewport).toHaveAttribute('tabindex','0')
  await viewport.press('ArrowRight')
  const offset=()=>viewport.evaluate(el=>el.scrollLeft)
  const alignment=()=>viewport.evaluate(el=>{
    const rects=Array.from(el.querySelectorAll('thead th'),th=>th.getBoundingClientRect())
    const header=rects[0]
    const right=el.getBoundingClientRect().right
    return rects.slice(1).every(r=>r.right<=header.right+1 || r.left>=right-1 ||
      (r.left>=header.right-1 && r.right<=right+1))
  })
  await expect.poll(offset).toBeGreaterThan(0)
  await expect.poll(alignment).toBe(true)
  await viewport.press('ArrowLeft')
  await expect.poll(offset).toBe(0)
  const next=row.getByRole('button',{name:'Next column'})
  // Put the control just above the fold, with its table below the screen.
  await next.evaluate(button=>{
    const sheet=button.closest('.territory-body')
    const bottom=Math.min(sheet.getBoundingClientRect().bottom,document.documentElement.clientHeight)
    sheet.scrollTop+=button.getBoundingClientRect().bottom-bottom+2
  })
  await expect(next).toBeInViewport({ratio:.99})
  await expect(first).not.toBeInViewport()
  await next.click()
  await expect(first).toBeInViewport({ratio:.99})
  await expect(viewport.locator('tbody th[scope=row]').first()).toBeInViewport({ratio:.99})
  for(let i=0;i<5 && await next.isEnabled();i++) await next.click()
  await expect(next).toBeDisabled()
  await expect(first).toBeInViewport()
  await expect(last).toBeInViewport()
  await expect(viewport.locator('tbody tr:first-child td:last-child')).toBeInViewport({ratio:.99})
  await expect.poll(()=>viewport.evaluate(el=>el.scrollWidth-el.clientWidth-el.scrollLeft)).toBeLessThanOrEqual(1)
  await expect.poll(alignment).toBe(true)
  await row.locator('summary').click()
  await expect(register.locator('table')).toHaveCount(0)
  await search.fill('California')
  await expect(register.locator('summary').first()).toContainText('California')
  await search.fill('zzzz')
  await expect(register.getByText('No matching fleets.')).toBeVisible()
  await register.getByRole('button',{name:'Reset filters'}).click()
  await expect(register.getByLabel('Page of fleets')).toHaveValue('1')
  await expect.poll(()=>books.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows the design capacity of unfinished energy links on the Czech map and on a phone', async ({ request, page }) => {
  test.setTimeout(120_000)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-02-01')
  await useBasemapOnly(page)
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?|$)/, async route => {
    const response = await fullView(route)
    const snapshot = await response.json()
    const power = snapshot.countries?.find(c => c.id === 'POL')?.energy?.physical
    if (power) {
      power.lines = [
        { a: 'POL', b: 'SWE', carrier: 4, used: 0, capacity: 0, pendingCapacity: 1.5, constructionMonths: 6 },
        { a: 'CZE', b: 'POL', carrier: 1, used: 0, capacity: 0, constructionMonths: 12 },
        { a: 'DEU', b: 'POL', carrier: 4, used: 1.2, capacity: 2, constructionMonths: 0 },
      ]
      power.terminal = { region: 'PL-PM', export: false, capacity: 2, fundedMonths: 17, duration: 30 }
    }
    await route.fulfill({ response, json: snapshot })
  })
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('POL')
  const navigation = page.getByRole('group', { name: 'Sekce území' })
  await expect(navigation).toBeVisible()
  const energy = navigation.getByRole('button', { name: 'Energie', exact: true })
  if (!await energy.isVisible()) await navigation.getByLabel('Další sekce').click()
  await energy.click()
  const panel = page.getByRole('region', { name: 'Elektřina a paliva' })
  await panel.getByText('Obchod s energiemi a trasy').click()
  await panel.getByLabel('Energetické toky na mapě').selectOption('-2')
  await expect(panel.getByText('Dovozní terminál LNG')).toBeVisible()
  await expect(panel).toContainText('17 / 30')
  const works = panel.locator('article').filter({ hasText: 'Zbývající práce v měsících' })
  await expect(works).toHaveCount(2)
  await expect(works.first()).toContainText('Projektovaná kapacita 1,5 TWh měsíčně')
  await expect(works.last()).not.toContainText('Projektovaná kapacita')
  await expect(works.locator('meter')).toHaveCount(0)
  await expect(panel).not.toContainText('0 / 0 TWh')
  await expect(page.locator('.trade-marker[title*="Ve výstavbě"]')).toHaveCount(2)
  await expect(page.locator('.trade-marker[title*="Projektovaná kapacita 1,5 TWh měsíčně"]')).toHaveCount(1)
  await expect(page.locator('.trade-marker[title*="60%"]')).toHaveCount(1)
  await page.setViewportSize({ width: 360, height: 760 })
  await expect.poll(() => panel.evaluate(node => node.scrollWidth - node.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows settled energy balances, fuel routes and electricity trends', async ({ request, page }) => {
  test.setTimeout(100000)
  const url = '/api/v1/worlds/world-2000'
  const start = await (await request.get(url + '?date=2000-01-01&territory=CZE')).json()
  const opening = start.countries.find(c => c.id === 'CZE').energy
  expect(opening.origin.source).toBe('Eurostat')
  expect(opening.physical).toBeFalsy()
  for (let i=0;i<2;i++) expect((await postCommand(request,url,{id:randomUUID(),kind:'month'})).ok()).toBe(true)
  const ranks = await (await request.get(url + '/rankings')).json()
  expect(ranks.rows.find(c=>c.id==='CZE').generation).toBeGreaterThan(0)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox',{name:'Explore country'}).selectOption('CZE')
  await chooseAdditionalSection(page,'Energy')
  const panel = page.getByRole('region',{name:'Electricity and fuels'})
  await expect(panel).toBeVisible()
  await expectNoDataSources(panel)
  await panel.getByText('Fuel stocks and refining').click()
  await expect(panel.getByText('Refined products',{exact:true}).first()).toBeVisible()
  await panel.getByText('Prices and history').click()
  await expect(panel.getByRole('img')).toHaveCount(3)
  await panel.getByText('Energy trade and routes').click()
  await expect(panel.getByText('Net energy trade',{exact:true})).toBeVisible()
  const routes = panel.getByLabel('Map energy flows')
  const markers = page.locator('.trade-marker[title*="TWh"]')
  await expect(routes.locator('option:checked')).toHaveText('List only')
  await expect(markers).toHaveCount(0)
  await routes.selectOption('-2')
  await expect(panel.locator('meter').first()).toBeVisible()
  await expect(page.locator('.trade-marker[title*="%"]').first()).toBeAttached()
  await routes.selectOption({label:'List only'})
  await expect(markers).toHaveCount(0)
  await routes.selectOption('1')
  await expect(routes).toHaveValue('1')
  await expect(markers.first()).toBeAttached()
  await panel.getByText('Energy maps').click()
  await panel.getByRole('button',{name:'Electricity price'}).click()
  await expect(markers).toHaveCount(0)
  const snapshot = await (await request.get(url + '?territory=CZ-10')).json()
  const grid = snapshot.countries.find(c => c.id === 'CZE').energy.physical
  const format = value => value.toLocaleString('en', { maximumFractionDigits: Math.abs(value) < .1 ? 5 : 3 }) + ' TWh'
  await page.getByLabel('Explore region').selectOption('CZ-10')
  await chooseAdditionalSection(page, 'Energy')
  await expect(panel.locator('.local .total')).toHaveText(format(grid.regions.find(r => r.region === 'CZ-10').generation))
  const national = panel.locator(':scope > details')
  await expect(national.locator('.total')).toBeHidden()
  await national.getByText('Czechia · National energy balance').click()
  await expect(national.locator('.total')).toHaveText(format(grid.plants.reduce((sum, item) => sum + item.output, 0)))
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows settled defense industry accounts and public sentiment', async ({ request, page }) => {
  test.setTimeout(110000)
  const url = '/api/v1/worlds/world-2000'
  const start = await (await request.get(url + '/security?territory=USA&date=2000-01-01')).json()
  expect(start.defense.industry).toBeFalsy()
  expect((await postCommand(request,url,{id:randomUUID(),kind:'month'})).ok()).toBe(true)
  const current = await (await request.get(url + '/security?territory=USA')).json()
  const book = current.defense.industry
  expect(book.firms.length).toBeGreaterThan(0)
  expect(book.budget).toBeCloseTo(book.domestic+book.imports+book.otherInvestment,6)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox',{name:'Explore country'}).selectOption('USA')
  await chooseAdditionalSection(page,'Military')
  const panel = page.getByRole('region',{name:'Defense industry',exact:true})
  await expect(panel).toBeVisible()
  await panel.getByText(/^Regional contractors/).click()
  await expect(panel.getByText('Operating result').first()).toBeVisible()
  await panel.getByText(/^Trade and export controls/).click()
  await panel.getByText('Spending debate').click()
  await expect(panel.getByText('Public support for orders')).toBeVisible()
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows regional transport scores and river freight on mobile', async ({ request, page }) => {
  const url = '/api/v1/worlds/world-2000'
  const opening = await (await request.get(url + '?date=2000-01-01&territory=CZE&regionalMetrics=true')).json()
  const elbe = opening.countries.find(c => c.id === 'CZE').regions.find(r => r.id === 'CZ-42').transport
  expect(elbe.river).toBe('Elbe')
  expect(elbe.activity).toBeFalsy()
  expect(elbe.project).toBeFalsy()
  expect(opening.countries.find(c => c.id === 'USA').regions[0].transport).toBeFalsy()
  for (let i=0;i<2;i++) expect((await postCommand(request,url,{id:randomUUID(),kind:'month'})).ok()).toBe(true)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox',{name:'Explore country'}).selectOption('CZE')
  await chooseAdditionalSection(page,'Transport')
  const panel = page.getByRole('region',{name:'Regional transport'})
  await expect(panel.getByText('Motorway coverage',{exact:true})).toBeVisible()
  await expect(panel.getByText('Rail quality',{exact:true})).toBeVisible()
  await expect(panel.getByText('Fuel consumed')).toBeVisible()
  await panel.getByLabel('Compare transport in').selectOption('CZ-42')
  await expect(panel.getByText('Elbe', { exact:true })).toHaveCount(1)
  await expect(panel.getByText('Handled / capacity')).toBeVisible()
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await panel.getByLabel('Compare transport in').selectOption('CZ-10')
  await expect(panel.getByText('Vltava', { exact:true })).toBeVisible()
  await panel.getByLabel('Compare transport in').selectOption('CZ-20')
  await expect(panel.getByText('Elbe', { exact:true })).toBeVisible()
  await expect(panel.getByText('Vltava', { exact:true })).toBeVisible()
})

test('rural maps share ranks for visible ties and distinguish zero from missing data', () => {
  const rows = [
    {id:'CHL',loss:0}, {id:'CZE',loss:.10004}, {id:'SVK',loss:.1},
    {id:'DEU',loss:.05}, {id:'GRL',loss:null}, {id:'BRA'},
  ]
  const ranks = (data,impact) => valueRanks(data,r=>r.loss,v=>(100*v).toFixed(2)+'%',impact)
  const expected = [
    {id:'CZE',label:'10.00%',rank:1}, {id:'SVK',label:'10.00%',rank:1},
    {id:'DEU',label:'5.00%',rank:3}, {id:'CHL',label:'0.00%',rank:null},
  ]
  expect(ranks(rows,true)).toEqual(expected)
  expect(ranks(rows.toReversed(),true)).toEqual(expected)
  expect(ranks(rows,false).at(-1)?.rank).toBe(4)
})

test('reports development, strategic minerals and world records at the selected date', async ({ request, page }) => {
  // Includes a cold world close, two atlas layers and a mobile layout pass.
  test.setTimeout(120_000)
  const url = '/api/v1/worlds/world-2000'
  const first = await (await request.get(url + '?date=2000-01-01&territory=CHL')).json()
  expect(first.records).toBeFalsy()
  expect(first.countries.find(c => c.id === 'CHL').progress).toBeFalsy()
  expect((await postCommand(request,url,{id:randomUUID(),kind:'month'})).ok()).toBe(true)
  const data = await (await request.get(url + '?territory=CHL')).json()
  const chile = data.countries.find(c => c.id === 'CHL')
  expect(chile.ageBands).toHaveLength(18)
  expect(chile.progress.minerals.find(m => m.mineral === 'Copper').documentedReserves).toBe(true)
  const opening = await (await request.get(url + '/rural?country=CHL&date=2000-01-01')).json()
  expect(opening.rows).toHaveLength(0)
  expect(opening.report).toBeFalsy()
  const farms = await (await request.get(url + '/rural?country=CHL')).json()
  expect(farms.date).toBe(data.date)
  expect(farms.rows).toHaveLength(198)
  expect(farms.report.history.at(-1).date).toBe(data.date)
  expect(farms.districts.reduce((sum,d)=>sum+d.land.woods,0)).toBeCloseTo(farms.report.forest,3)
  expect(farms.districts.reduce((sum,d)=>sum+(d.farm.affectedJobs??0),0)).toBeCloseTo(farms.report.farmJobsLost,5)
  const ruralRow = farms.rows.find(row => row.id==='CHL')
  const fields = farms.districts.reduce((sum,d)=>sum+d.land.fields,0)
  for(const [key,read] of [['irrigation',d=>d.land.irrigation],['waterStress',d=>d.land.farmWaterStress]]){
    const average = farms.districts.reduce((sum,d)=>sum+d.land.fields*read(d),0)/fields
    expect(ruralRow[key]).toBeCloseTo(average,9)
  }
  expect(ruralRow.farmJobsLost).toBe(farms.report.farmJobsLost)
  for(const row of farms.rows.filter(row=>row.irrigation==null)){
    expect(row.waterStress==null).toBe(true)
    expect(row.fertility==null).toBe(true)
    expect(row.productivity==null).toBe(true)
  }
  const archive = await (await request.get(url + '/minerals?mineral=Copper&date=2000-01-01')).json()
  expect(archive.rows).toHaveLength(0)
  const report = await (await request.get(url + '/minerals?mineral=Copper')).json()
  expect(report.date).toBe(data.date)
  const sites = report.rows.flatMap(row => row.sites ?? [])
  expect(new Set(sites.map(s => s.region)).size).toBe(sites.length)
  const mining = report.rows.find(row => row.id === 'CHL')
  expect(mining.sites.reduce((sum,s) => sum + s.economic,0)).toBeCloseTo(mining.reserves,3)
  expect(data.records.every(r => r.achieved <= data.date)).toBe(true)
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox',{name:'Explore country'}).selectOption('CHL')
  await chooseAdditionalSection(page,'Development')
  const panel = page.getByRole('region',{name:'Population and development'})
  const rural = panel.locator('details.rural')
  await rural.getByText('Agriculture, fisheries and forests',{exact:true}).click()
  await rural.getByLabel('Monthly history').selectOption('volume')
  if (farms.report.history.length === 1) {
    const value = new Intl.NumberFormat('en-US', {maximumSignificantDigits:4}).format(farms.report.history[0].volume)
    await expect(rural.getByText('Trend starts with the second monthly report · ' + value,{exact:true})).toBeVisible()
    await expect(rural.locator('svg.history')).toHaveCount(0)
  } else {
    await expect(rural.locator('svg.history rect')).toHaveCount(farms.report.history.length)
    await expect(rural.locator('svg.history rect').first()).toBeVisible()
  }
  await rural.getByText('Farm inputs and trade',{exact:true}).click()
  const grain = farms.report.feed
  expect(grain.opening + grain.produced + grain.imports).toBeCloseTo(grain.used + grain.exports + grain.closing + (grain.storageLoss ?? 0), 6)
  const feedLedger = rural.locator('.book').filter({hasText:'Feed grain'})
  const grainAmount = n => new Intl.NumberFormat('en-US', {maximumSignificantDigits:4}).format(n)
  await expect(feedLedger.getByText(grainAmount(grain.opening)+' / '+grainAmount(grain.closing),{exact:true})).toBeVisible()
  const feedLoss = feedLedger.locator('dl>div').filter({hasText:'Storage losses'})
  if (grain.storageLoss > 0) await expect(feedLoss.locator('dd')).toHaveText(grainAmount(grain.storageLoss)+' kt')
  else await expect(feedLoss).toHaveCount(0)
  await rural.getByText('Farm inputs and trade',{exact:true}).click()
  await rural.getByText('Land use by region',{exact:true}).click()
  await expect(rural.locator('.strip')).toBeVisible()
  await expect(rural.getByText('Farms in distress',{exact:true})).toBeVisible()
  await expect(rural.getByText('Local jobs affected',{exact:true})).toBeVisible()
  await rural.getByText('Compare countries',{exact:true}).click()
  await expect(rural.locator('dt:visible').filter({hasText:'Fields equipped for irrigation'})).toBeVisible()
  await expect(rural.locator('dt:visible').filter({hasText:'Water stress on cropland'})).toBeVisible()
  await rural.getByLabel('Indicator').selectOption('irrigation')
  await expect(rural.locator('p[aria-live]')).toContainText('%')
  await rural.getByLabel('Indicator').selectOption('waterStress')
  await expect(rural.locator('p[aria-live]')).toContainText('Chile')
  if (ruralRow.waterStress===0) await expect(rural.locator('p[aria-live]')).toHaveText('Chile · 0%')
  await expect(rural.locator('.rural-map circle[aria-hidden]')).toHaveCount(1)
  await rural.getByLabel('Indicator').selectOption('farmJobsLost')
  if (ruralRow.farmJobsLost===0) await expect(rural.locator('p[aria-live]')).toHaveText('Chile · 0')
  await rural.getByLabel('Indicator').selectOption('cover')
  await expect(rural.locator('svg circle').first()).toBeVisible()
  await rural.getByText('Show all',{exact:true}).click()
  await expect(rural.locator('ol li')).toHaveCount(198)
  await expectNoDataSources(rural)
  await panel.getByText('Strategic minerals',{exact:true}).click()
  await panel.getByText('World map and rankings',{exact:true}).click()
  const resources = panel.locator('details.mineral-atlas')
  await expect(resources).not.toHaveCSS('position','fixed')
  await resources.getByLabel('Mineral',{exact:true}).selectOption('Copper')
  await expect(resources.locator('svg circle').first()).toBeVisible()
  await resources.getByLabel('Map layer').selectOption('flows')
  await resources.getByLabel('Map filter').selectOption('CHL')
  await expect(resources.locator('svg g path').first()).toBeVisible()
  await resources.getByLabel('World ranking').selectOption('exported')
  await expect(resources.locator('ol')).toContainText('Chile')
  await panel.getByText(/^Copper ·/).click()
  await expect(panel.getByText('Extracted / discovered').filter({visible:true})).toBeVisible()
  await expectNoDataSources(panel)
  await expect(panel.getByText('Demand covered').filter({visible:true})).toBeVisible()
  await expect(panel.getByText('Demand beyond domestic extraction').filter({visible:true})).toBeVisible()
  await panel.getByText('Age and social mobility').click()
  await expect(panel.getByText('85+',{exact:true})).toBeVisible()
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await page.setViewportSize({width:1366,height:900})
  await page.getByRole('button',{name:'Rankings',exact:true}).click()
  const modal = page.getByRole('dialog',{name:'World journal'})
  await modal.getByText('World records',{exact:true}).click()
  await expect(modal.getByText(/^CHN ·/).first()).toBeVisible()
})

test('shows settled cross-border income and project progress on mobile', async ({page,request}) => {
  const url = '/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-02-01')
  await page.setViewportSize({width:360,height:720})
  await useBasemapOnly(page)
  await page.goto('/')
  const picker = page.getByRole('combobox',{name:'Explore country'})
  await picker.selectOption('LUX')
  await page.getByRole('button',{name:'Economy',exact:true}).click()
  const dashboard = page.getByRole('region',{name:'Economic dashboard'})
  await dashboard.getByText('Cross-border work and remittances',{exact:true}).click()
  await expect(dashboard.getByText('Commuters in / out')).toBeVisible()
  await dashboard.getByText('Resident income and transit',{exact:true}).click()
  await expect(dashboard.getByText('Gross national income')).toBeVisible()
  await expect.poll(()=>dashboard.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await expectNoDataSources(dashboard)
  await page.getByRole('button',{name:'Close details',exact:true}).click()
  await picker.selectOption('GNQ')
  await chooseAdditionalSection(page,'Development')
  const panel = page.getByRole('region',{name:'Population and development'})
  await panel.getByText(/^Zafiro/).click()
  await expect(panel.getByText('Construction progress')).toBeVisible()
  await expect.poll(()=>panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('pages regional bases and separates dated postings from current staffing', async ({page,request}) => {
  test.setTimeout(90_000)
  await useBasemapOnly(page)
  const data = await (await request.get('/api/v1/worlds/world-2000/security?territory=USA&view=military')).json()
  const size = n => new Intl.NumberFormat('en').format(n)
  expect(data.stations.length).toBeGreaterThan(12)
  expect(data.postings.length).toBeGreaterThan(12)
  await page.setViewportSize({width:375,height:720})
  await page.goto('/')
  await page.locator('.country-picker').selectOption('USA')
  await chooseAdditionalSection(page,'Military')
  const register = page.locator('.station-register')
  await register.getByText('Regional bases',{exact:true}).click()
  const bases = register.locator('.station-directory')
  const row = bases.locator('.base-entry')
  await expect(row).toHaveCount(12)
  const first = data.stations.slice().sort((a,b)=>(b.permanent+b.temporary)-(a.permanent+a.temporary))[0]
  await expect(row.first().locator('.entry-line')).toContainText(size(first.permanent+first.temporary))
  await bases.getByRole('button',{name:'Next bases'}).click()
  await expect(bases.getByLabel('Page of bases')).toHaveValue('2')
  await bases.getByLabel('Search bases').fill('US-CA')
  await bases.getByLabel('Base category').selectOption('Land')
  const selected = data.stations.filter(s=>s.region==='US-CA'&&s.branch==='Land')
  expect(selected).toHaveLength(1)
  await expect(row).toHaveCount(1)
  await expect(row).toContainText('California')
  await row.locator('summary').first().click()
  await expect(row).toContainText(size(selected[0].permanent)+' / '+size(selected[0].temporary))
  await bases.getByLabel('Search bases').fill('nonexistent')
  await expect(row).toHaveCount(0)
  await bases.getByRole('button',{name:'Reset filters'}).click()
  await expect(bases.getByLabel('Page of bases')).toHaveValue('1')
  await bases.getByLabel('Base presence').selectOption('foreign')
  const overseas=data.stations.filter(s=>s.host!==s.country)
  await expect(row).toHaveCount(Math.min(overseas.length,12))
  const history = bases.locator('.posting-history')
  await history.locator('summary').first().click()
  const postings = history.locator('.posting')
  await expect(postings).toHaveCount(12)
  const last = data.postings.slice().sort((a,b)=>b.since.localeCompare(a.since))[0]
  await expect(postings.first().locator('time')).toHaveAttribute('datetime',last.since)
  await expect(postings.first().locator('.entry-line b')).toContainText(size(last.personnel))
  await history.getByRole('button',{name:'Next postings'}).click()
  await history.getByLabel('Search postings').fill('California')
  await expect(postings.first()).toContainText('California')
  await postings.first().locator('summary').click()
  const unit = await postings.first().locator('p b').innerText()
  await postings.first().getByRole('button',{name:'Only this formation'}).click()
  await expect(history.locator('summary').first()).toBeFocused()
  await expect(history.getByLabel('Search postings')).toHaveValue('')
  await expect(postings).toHaveCount(Math.min(12,data.postings.filter(p=>p.formation===unit).length))
  await expect(history.locator(':scope > p').last()).toContainText(unit)
  expect(await bases.evaluate(e=>e.scrollWidth-e.clientWidth)).toBeLessThanOrEqual(1)
  await history.getByRole('button',{name:'Reset filters'}).click()
  await expect(postings).toHaveCount(12)
})

test('shows estimated stations and observed conflict months on mobile',async({page,request})=>{
  test.setTimeout(60_000)
  const url='/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-02-01')
  // Other tests may already have advanced the shared world beyond the end of this episode.
  const profile = await (await request.get(url + '/security?territory=USA')).json()
  const original = profile.episodes.find(e => e.sideA === 'ETH' && e.sideB === 'ERI' &&
    e.chronicle?.timeline.some(m => m.date.startsWith('2000-01')))
  expect(original).toBeTruthy()
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox',{name:'Explore country'}).selectOption('USA')
  await chooseAdditionalSection(page,'Military')
  const atlas=page.getByRole('region',{name:'Regional stationing and conflicts'})
  await atlas.getByText('Regional bases',{exact:true}).click()
  await atlas.getByLabel('Base category').selectOption('Land')
  await expect(atlas.getByText('Simulated posting under a treaty framework').first()).toBeVisible()
  await atlas.getByText('Conflicts',{exact:true}).click()
  await atlas.getByLabel('Conflict scope').selectOption('world')
  await atlas.getByLabel('Conflict filter').selectOption(original.end ? 'past' : 'open')
  const episode = atlas.locator('details').filter({ has: page.locator(':scope > summary').filter({ hasText: /^ETH · ERI/ }) })
    .filter({ has: page.getByText(original.name, { exact: true }) })
  await episode.locator(':scope > summary').click()
  await episode.getByText('Monthly intensity').click()
  await expect(episode.getByText(/January 2000 ·/)).toBeVisible()
  await page.setViewportSize({width:360,height:720})
  await expect.poll(()=>atlas.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
})

test('shows local currency boards, party plans and settled provincial investment', async ({ request, page }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  await page.goto('/')
  await page.getByLabel('Explore country').selectOption('CHN')
  const plan = page.locator('details').filter({ has: page.locator('summary').filter({ hasText: 'Five-year plan' }) }).last()
  await plan.locator('summary').first().click()
  await expect(plan.getByText('Annual growth target')).toBeVisible()
  const region = page.getByLabel('Explore region')
  await region.selectOption('CN-GD')
  await page.getByText('Local government and environment', { exact: true }).click()
  await expect(page.getByText('Residents registered elsewhere')).toBeVisible()
  await expect(page.getByText('Monthly direct investment')).toBeVisible()
  for (const [id, quote] of [['HKG', '7.8 HKD'], ['MAC', '8.034 MOP']]) {
    await region.selectOption(id)
    await expect(page.getByText(quote, { exact: true })).toBeVisible()
    const profile = await (await request.get(world + '/profile?territory=' + id)).json()
    expect(profile.currency.id).toBe(quote.split(' ')[1])
    expect(profile.currency.unitsPerDollar).toBeCloseTo(Number.parseFloat(quote), 4)
  }
})

test('publishes political offices by party in live and archived reports', async ({ request }) => {
  test.setTimeout(120_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-03-01')
  const opening = await (await request.get(world + '?date=2000-01-01&territory=CHE')).json()
  expect(opening.countries.find(c => c.id === 'CHE').leader.affiliation).toBe("Swiss People's Party")
  for (const id of ['CHE', 'USA', 'CZE', 'HRV', 'GNB']) {
    const response = await request.get(world, { params: { territory: id } })
    expect(response.status()).toBe(200)
    const { countries } = await response.json()
    const country = countries.find(c => c.id === id)
    const life = country.politics
    expect(JSON.stringify(country)).not.toMatch(/office\/\d+\/|(?:nominee|executive|acting)\/[^"/]+\/\d+/)
    expect(life.officeParty).toBeTruthy()
    expect(life.power.leader.name).toBe(life.officeParty)
    for (const p of life.parties) {
      expect(p.leader.name).toBe(p.name)
      for (const wing of p.organization?.wings ?? []) expect(wing.candidate).toBe(p.name)
      if (p.organization?.congress) expect(p.organization.congress.chair).toBe(p.name)
    }
    for (const minister of life.ministers) expect(minister.name).toBe('')
    expect(JSON.stringify(life)).not.toMatch(/Adolf Ogi|Bill Clinton|George W\. Bush|Al Gore|Miloš Zeman|Václav Havel/)
    if (id === 'CHE') {
      expect(life.ministers).toHaveLength(7)
      if (life.asOf.startsWith('2000-')) expect(life.officeParty).toBe("Swiss People's Party")
      expect(country.leader.affiliation).toBe(life.officeParty)
    }
  }
})

test('shows adopted strategy and reconciles monthly changes on mobile', async ({ request, page }) => {
  test.setTimeout(150_000)
  const url = '/api/v1/worlds/world-2000'
  await advanceUntil(request, url, '2000-03-01')
  const state = await (await request.get(url + '?territory=ZAF')).json()
  const course = state.countries.find(c => c.id === 'ZAF').progress.course
  expect(course.adopted <= state.date).toBeTruthy()
  expect(course.priority).not.toBe(course.secondary)
  expect(course.sectors).toHaveLength(15)
  const changes = course.changes
  expect(changes.productivity + changes.employment).toBeCloseTo(changes.output, 9)
  expect(changes.births - changes.deaths + changes.netMigration + changes.otherPopulation).toBe(changes.population)
  const security = await (await request.get(url + '/security?territory=ZAF')).json()
  const stores = security.defense.stores
  expect(stores.opening + stores.produced).toBeCloseTo(stores.used + stores.closing, 8)
  await page.setViewportSize({ width: 360, height: 720 })
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('ZAF')
  await chooseAdditionalSection(page, 'Development')
  const panel = page.getByRole('region', { name: 'Population and development' })
  await panel.getByText('What changed this month?').click()
  await panel.getByText('National strategy and promises').click()
  await panel.getByText('Ten-year goal and reform progress').click()
  await expect(panel.getByText('At adoption → now')).toBeVisible()
  await panel.getByText('What drove output, debt and reserves?').click()
  await expect(panel.getByText('Net reserve purchases')).toBeVisible()
  await panel.getByText('Migration by age and skills').click()
  await expect(panel.getByText('Educated migrants')).toBeVisible()
  await panel.getByText('Foreign investment by industry').click()
  await expect(panel.getByText('Employment contribution (pp)')).toBeVisible()
  await expect(panel.getByText('Primary objective')).toBeVisible()
  await expectNoDataSources(panel)
  await expect.poll(() => panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('distinguishes a chamber vote from executive dissolution at narrow widths', async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 800 })
  await useBasemapOnly(page)
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('POL')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Political profile' })
  const rules = panel.getByText('Succession and constitutional rules')
  await rules.press('Enter')
  await expect(panel.getByText('Only after loss of confidence')).toBeVisible()
  await expect(panel.getByText('Two thirds of all members', { exact: true })).toBeVisible()
  await expectNoDataSources(panel)
  await expect.poll(() => panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  await page.getByRole('button', { name: 'Close details', exact: true }).click()
  await expect(page.getByRole('dialog', { name: 'Territory details' })).toBeHidden()
  await country.selectOption('ESP')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const advice = panel.getByText('On the advice of the government')
  await expect(advice).toHaveCount(1)
  if (!await advice.isVisible()) await rules.press('Enter')
  await expect(advice).toBeVisible()
  await expect(panel.getByText('Time to early elections')).toBeVisible()
  const minimum = panel.getByText('Minimum time from first rejection')
  await expect(minimum).toBeVisible()
  await expect(minimum.locator('..')).toContainText('2 months')
  await expect(panel.getByText('Minimum interval waived', { exact: false })).toBeVisible()
  await expect(panel.getByText('Parliamentary vote on early elections')).toHaveCount(0)
  await expect.poll(() => panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('reports presidential appointments and independent chamber powers without personal names', async ({ request }) => {
  const panel = async id => {
    const response = await request.get('/api/v1/worlds/world-2000?date=2000-01-01&layers=0&territory=' + id + '&panel=politics')
    expect(response.ok()).toBeTruthy()
    const c = (await response.json()).countries.find(item => item.id === id)
    return c.institutions.constitution
  }
  const russian = await panel('RUS')
  expect(russian.procedure.ministry).toMatchObject({ censure: 'Repeat', refusals: 3, appointOnRefusal: true })
  expect(JSON.stringify(russian)).not.toMatch(/putin|yeltsin|vladimir|boris/i)
  expect(russian.nomination ?? null).toBeNull()
  expect(russian.censure ?? null).toBeNull()
  const belarus = await panel('BLR')
  expect(belarus.procedure.ministry).toMatchObject({ actingOnRefusal: true, refusals: 2, protectedMonths: 12 })
  expect(belarus.procedure.limits).toMatchObject({ firstMonths: 12, formationException: false })
  expect(russian.procedure.limits.formationException).toBe(true)
  expect((await panel('TGO')).procedure.ministry.censure).toBe('ConstructiveTwoThirds')
  expect((await panel('NAM')).procedure.ministry.censure).toBe('Minister')
  expect((await panel('KAZ')).procedure.ministry.chambers).toBe('Both')
  const haiti = await panel('HTI')
  expect(haiti.procedure.ministry).toMatchObject({ chambers: 'Both', eitherMayCensure: true })
  expect(haiti.summary.chamber.vacant).toBe(83)
  expect(haiti.investiture ?? null).toBeNull()
  expect(haiti.upperInvestiture ?? null).toBeNull()
})

test('reads a presidential cabinet procedure at narrow widths', async ({ page, request }) => {
  test.setTimeout(120000)
  await advanceUntil(request, '/api/v1/worlds/world-2000', '2000-02-01')
  await page.setViewportSize({ width: 360, height: 800 })
  await useBasemapOnly(page)
  await page.goto('/')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('RUS')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Political profile' })
  await panel.getByText('Succession and constitutional rules').press('Enter')
  await expect(panel.getByText('Second majority within three months')).toBeVisible()
  await expect(panel.getByText('Except after failed nominations', { exact: false })).toBeVisible()
  await expect(panel.getByText('Rejections before an early election')).toBeVisible()
  await expect(panel.getByText('Appointment before early elections', { exact: false })).toBeVisible()
  await expect(panel.getByText('Cabinet nomination', { exact: true })).toBeVisible()
  await expectNoDataSources(panel)
  // Vladimir is also a region in the live electorate after the January close.
  await expect(panel.locator('summary').filter({ hasText: /^Vladimir · authority/ })).toHaveCount(1)
  await expect(panel).not.toContainText(/putin|yeltsin|boris|путин|ельцин|борис/i)
  const offices = panel.getByRole('region', { name: 'Institutions and mandates' })
  await expect(offices).toBeVisible()
  await expect(offices).not.toContainText(/vladimir|владимир/i)
  await expect.poll(() => panel.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
})

test('reports formation deadlines and protected terms under the current charter', async ({ request }) => {
  const panel = async id => {
    const response = await request.get('/api/v1/worlds/world-2000?date=2000-01-01&layers=0&territory=' + id + '&panel=politics')
    expect(response.ok()).toBeTruthy()
    const c = (await response.json()).countries.find(item => item.id === id)
    return c.institutions.constitution
  }
  const elected = await panel('BGR')
  expect(elected.procedure.dissolution).toBe('FailedFormation')
  expect(elected.procedure.formation).toMatchObject({ attempts: 3, ranked: true, independentCaretaker: true })
  expect(elected.procedure.limits.lastMonths).toBe(3)
  expect(elected.formation ?? null).toBeNull()
  const fixed = await panel('SWE')
  expect(fixed.procedure.formation).toMatchObject({ attempts: 4, ordinaryWindow: 3 })
  expect(fixed.procedure.limits.retainCalendar).toBe(true)
  expect(fixed.ordinaryPoll ?? null).toBeNull()
})

test('reports the two legislative routes to the presidency without naming a person', async ({ request }) => {
  const panel = async id => {
    const response = await request.get('/api/v1/worlds/world-2000?date=2000-01-01&layers=0&territory=' + id + '&panel=politics')
    expect(response.ok()).toBeTruthy()
    const c = (await response.json()).countries.find(item => item.id === id)
    return c.institutions.constitution
  }
  const temporary = await panel('PSX')
  expect(temporary.summary.succession).toBe('Concurrent elections by agreement')
  expect(temporary.mandate.years ?? null).toBeNull()
  expect(temporary.mandate.next ?? null).toBeNull()
  expect(temporary.mandate.limit ?? null).toBeNull()
  const linked = await panel('SAH')
  expect(linked.summary.succession).toBe('Head of state by party office')
  expect(linked.mandate ?? null).toBeNull()
  const lists = await panel('GUY')
  expect(lists.summary.succession).toBe('Presidency decided by list votes')
  expect(lists.head).toContain('Progressive Party')
  expect(lists.mandate.joint.terms).toBe(1)
  const members = await panel('KIR')
  expect(members.summary.succession).toBe('Popular election after parliamentary nomination')
  expect(members.head).toBe('Maneaban Te Mauri')
  expect(members.mandate).toMatchObject({
    limit: 3, years: 4, joint: { terms: 2, confidenceDissolves: true, nominees: [] },
  })
  expect(members.summary.chamber).toMatchObject({ cabinet: 14, opposition: 11, unassigned: 17, total: 42 })
  expect(JSON.stringify([members, lists])).not.toMatch(/Teburoro|Tito|Bharrat|Jagdeo|https?:|source|estimate/i)
})

test('compares constitutional powers on a single archived date and keeps the politics panel compact', async ({ page, request }) => {
  test.setTimeout(120_000)
  const base = '/api/v1/worlds/world-2000'
  const snapshot = '2000-01-01'
  const compare = base + '/institutions?first=CZE&second='
  expect((await request.get(compare + 'CZE')).status()).toBe(400)
  expect((await request.get(compare + 'invalid')).status()).toBe(404)
  const response = await request.get(compare + 'GBR&date=' + snapshot)
  expect(response.ok()).toBeTruthy()
  expect(response.headers()['cache-control']).toContain('no-store')
  const result = await response.json()
  expect(result).toMatchObject({
    date: snapshot, left: { id: 'CZE', form: 'Republic' }, right: { id: 'GBR', form: 'Constitutional monarchy' },
  })
  for (const country of [result.left, result.right]) {
    expect(Object.keys(country.legal)).toHaveLength(10)
    expect(Math.abs(Object.values(country.legal).reduce((a, b) => a + b, 0) - 100)).toBeLessThan(.51)
  }
  expect(JSON.stringify(result)).not.toMatch(/Havel|Zeman|Elizabeth|Blair|https?:|source|estimate/i)
  const path = base + '?date=' + snapshot + '&layers=0&territory=CZE&panel='
  const getPanel = async mode => (await (await request.get(path + mode)).json()).countries.find(c => c.id === 'CZE')
  const basic = await getPanel('basic')
  expect(basic.form).toBe(result.left.form)
  expect(basic.institutions?.constitution).toBeUndefined()
  const profile = await getPanel('politics')
  expect(profile.institutions.constitution.summary).toEqual(result.left)
  expect(JSON.stringify(profile.institutions.constitution)).not.toMatch(/Havel|Zeman|https?:/i)

  const reads = []
  page.on('request', r => {
    const url = new URL(r.url())
    if (url.pathname === base + '/institutions') reads.push(url.searchParams)
  })
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption(snapshot)
  await page.getByRole('combobox', { name: 'Map indicator' }).selectOption('form')
  await expect(page.getByText('Elective or joint monarchy', { exact: true })).toBeVisible()
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const panel = page.getByRole('region', { name: 'Political profile' })
  await panel.getByText('Distribution of power', { exact: true }).press('Enter')
  const distribution = panel.getByRole('table', { name: 'Distribution of power' })
  await expect(distribution.getByRole('rowheader')).toHaveCount(10)
  await panel.getByText('Succession and constitutional rules').press('Enter')
  await expect(panel.getByText('Election by parliament').first()).toBeVisible()
  await expect(panel.getByText('Majority of members present', { exact: true })).toBeVisible()
  await expect(panel.getByText('Motion of no confidence', { exact: true })).toBeVisible()
  await expect(panel.getByText('Last investiture', { exact: false })).toHaveCount(0)
  await panel.getByText('Military mandates').press('Enter')
  await expect(panel.getByText('Required consent').first()).toBeVisible()
  await panel.getByText('Compare institutions').press('Enter')
  const select = panel.locator('.comparison select').first()
  await expect(select).toBeVisible()
  expect(reads).toHaveLength(0)
  await select.selectOption('GBR')
  const table = panel.getByRole('table', { name: 'Comparison of institutions' })
  await expect(table.getByText('Constitutional monarchy', { exact: true })).toBeVisible()
  expect(reads).toHaveLength(1)
  expect(Object.fromEntries(reads[0])).toEqual({ first: 'CZE', second: 'GBR', date: snapshot })
  await expect(panel.getByLabel('Institutional comparison')).toHaveValue('legal')
  const power = panel.getByRole('table', { name: 'Power by institution' })
  await expect(power.getByRole('rowheader')).toHaveCount(10)
  await expect(power).not.toContainText('NaN')
  expect(reads).toHaveLength(1)
  await select.selectOption('FRA')
  await expect(table.getByText('Semi-presidential system', { exact: true })).toBeVisible()
  await expect(table.getByText('Constitutional monarchy', { exact: true })).toHaveCount(0)
  await expectNoDataSources(panel)
  await page.setViewportSize({ width: 360, height: 740 })
  await expect(table).toBeVisible()
  for (const block of [panel.locator('.constitution'), table, distribution, power]) {
    await expect.poll(() => block.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  }
})

test('shows actual influence and succession in Czech on a phone without personal names', async ({ page, request }) => {
  test.setTimeout(120_000)
  const base = '/api/v1/worlds/world-2000'
  const before = (await (await request.get(base + '/institutions?first=GBR&second=FRA')).json()).date
  if (before < '2000-02-01') expect((await postCommand(request, base, { id: randomUUID(), kind: 'month' })).ok()).toBe(true)
  const report = await (await request.get(base + '/institutions?first=GBR&second=FRA')).json()
  for (const country of [report.left, report.right]) {
    expect(Object.keys(country.actual)).toHaveLength(10)
    expect(Math.abs(Object.values(country.actual).reduce((a, b) => a + b, 0) - 100)).toBeLessThan(.51)
    for (const n of Object.values(country.trust)) expect(n >= 0 && n <= 100).toBeTruthy()
  }
  await page.setViewportSize({ width: 360, height: 740 })
  await useBasemapOnly(page)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({ language: 'cs' })))
  await page.goto('/')
  await page.getByLabel('Vybrat stát', { exact: true }).selectOption('GBR')
  await page.locator('.territory-navigation').getByRole('button', { name: 'Politika', exact: true }).click()
  const profile = page.locator('.politics-profile')
  await profile.getByText('Rozložení moci', { exact: true }).click()
  const diagram = profile.getByRole('table', { name: 'Rozložení moci' })
  await expect(diagram.getByRole('rowheader')).toHaveCount(10)
  await expect(diagram).not.toContainText('—')
  await profile.getByText('Nástupnictví a ústavní pravidla').click()
  await expect(profile.getByText('Sdílená koruna', { exact: true })).toBeVisible()
  await expect(profile.getByText('Nástup na trůn', { exact: true })).toBeVisible()
  await profile.getByText('Porovnat instituce').click()
  await profile.getByRole('combobox', { name: 'Stát pro porovnání' }).selectOption('FRA')
  await expect(profile.getByText('Poloprezidentský systém', { exact: true })).toBeVisible()
  await expect(profile.locator('.constitution')).not.toContainText(/Elizabeth|Blair|Churchill|Havel|Zeman/i)
  await expectNoDataSources(profile)
  for (const block of [profile.locator('.constitution'), profile.locator('.comparison')]) {
    await expect.poll(() => block.evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  }
})

test('distinguishes direct election of a premier from head of state succession', async ({ page }) => {
  await useBasemapOnly(page)
  await page.goto('/')
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  const country = page.getByRole('combobox', { name: 'Explore country' })
  await country.selectOption('ISR')
  await page.getByRole('button', { name: 'Politics', exact: true }).click()
  const profile = page.getByRole('region', { name: 'Political profile' })
  await profile.getByText('Succession and constitutional rules').click()
  const field = name => profile.locator('.constitution dl > div').filter({ has: page.getByText(name, { exact: true }) }).getByRole('definition')
  await expect(field('Succession')).toHaveText('Election by parliament')
  await expect(field('Selection of the prime minister')).toHaveText('Direct election')
  await expect(field('Cabinet presentation period')).toContainText('45')
  await expect(profile.locator('.constitution')).not.toContainText(/Barak|Sharon|Weizman/i)
  await country.selectOption('CZE')
  await expect(field('Selection of the prime minister')).toHaveCount(0)
})

test('split shipments show the same freight on both invoices and leave services off the train', () => {
  const sale = { mode: 'rail', via: 'AUT', freight: .9, days: 4, amount: 110, cargo: 90,
    additional: { mode: 'mixed', via: 'DEU', days: 8, amount: 30, freight: .4 } }
  const purchase = { ...sale, cargo: undefined, goods: [90, ...Array(14).fill(0), 20] }
  expect(tradeContents(purchase)).toEqual({ goods: 90, services: 20 })
  expect(tradeContents(sale)).toEqual(tradeContents(purchase))
  expect(tradeContents({ ...sale, cargo: undefined })).toBeNull()
  expect(tradeContents({ ...sale, cargo: 0 })).toEqual({ goods: 0, services: 110 })
  expect(tradeContents({ ...sale, cargo: 110.00000000001 }).services).toBe(0)
  const routes = tradeShipments(purchase)
  expect(routes).toEqual(tradeShipments(sale))
  expect(routes[0]).toEqual({ mode: 'rail', via: 'AUT', freight: .5, days: 4, amount: 60 })
  expect(routes[1]).toEqual(sale.additional)
  expect(tradeShipments({ ...sale, additional: null })[0].amount).toBeNull()
  expect(tradeShipments({ ...sale, freight: 0, additional: null })).toHaveLength(0)
  expect(tradeShipments(undefined)).toHaveLength(0)
})

test('world trade shows the selected market, rankings and a compact mobile layout', async ({ request, page }) => {
  test.setTimeout(150_000)
  const world = '/api/v1/worlds/world-2000'
  await advanceUntil(request, world, '2000-02-01')
  const view = await request.get(world + '/commerce?country=CZE&product=Chips')
  expect(view.ok()).toBe(true)
  const settled = await view.json()
  expect(settled.book.products).toHaveLength(20)
  expect(settled.rows.length).toBeGreaterThan(180)
  const spent = settled.book.invoices.reduce((sum, bill) => sum + bill.amount + bill.duty + bill.freight, 0)
  expect(spent).toBeCloseTo(settled.orders.matchedUsd, 6)
  expect(spent).toBeLessThanOrEqual(settled.orders.approvedUsd + .00001)
  expect(settled.rows.some(row => row.sale?.freight > 0)).toBe(true)
  expect((await request.get(world + '/commerce?country=CZE&product=unknown')).status()).toBe(400)
  expect((await request.get(world + '/commerce?country=CZE&date=2000-01-01')).status()).toBe(404)
  await page.goto('/')
  await page.getByRole('combobox', { name: 'Explore country' }).selectOption('CZE')
  await chooseAdditionalSection(page, 'Economy')
  await page.getByRole('button', { name: 'World trade', exact: true }).click()
  const modal = page.getByRole('dialog', { name: 'World trade' })
  await expect(modal.getByRole('combobox', { name: 'Market' })).toHaveValue('Chips')
  await expect(modal.getByRole('group', { name: 'Semiconductors' })).toBeVisible()
  await modal.getByLabel('Market', { exact: true }).selectOption('Machinery')
  await expect(modal.getByRole('group', { name: 'Machinery' })).toBeVisible()
  await modal.getByRole('button', { name: 'Rankings' }).click()
  await modal.getByRole('searchbox').fill('DEU')
  await expect(modal.getByRole('listitem')).toHaveCount(1)
  await modal.getByRole('listitem').getByRole('button').click()
  await expect(modal.getByRole('heading', { name: /Germany.*Machinery/ })).toBeVisible()
  await expect(modal.getByText('Total cost to buyer', { exact: true })).toBeVisible()
  await modal.getByRole('button', { name: 'Regions', exact: true }).click()
  await expect(modal.getByRole('combobox', { name: 'Market' })).toHaveCount(0)
  await expect(modal.locator('.strip')).toHaveCount(0)
  const regions = settled.book.regions
  const arrivals = regions.reduce((s, r) => s + r.delivered, 0)
  expect(arrivals).toBeGreaterThan(0)
  expect(arrivals).toBeCloseTo(regions.reduce((s, r) => s + r.distributed, 0), 6)
  const first = modal.locator('.market-region').first()
  const recipient = [...regions].sort((a, b) => b.delivered - a.delivered || a.region.localeCompare(b.region))[0]
  expect(recipient.from).toBeTruthy()
  await expect(first).toHaveAttribute('data-region', recipient.region)
  const filter = modal.getByRole('searchbox', { name: 'Find a region' })
  await filter.fill('cz-10')
  await expect(modal.locator('.market-region')).toHaveCount(1)
  await expect(first).toHaveAttribute('data-region', 'CZ-10')
  await filter.fill('none-matching')
  await expect(modal.getByText('No matching regions.')).toBeVisible()
  await filter.clear()
  const sorting = modal.getByLabel('Sort regions by')
  await sorting.selectOption('access')
  const remote = [...regions].sort((a, b) => a.access - b.access || a.region.localeCompare(b.region))[0]
  await expect(first).toHaveAttribute('data-region', remote.region)
  await sorting.selectOption('delivered')
  await first.locator('summary').click()
  await expect(first.getByText('Supplying region', { exact: true })).toBeVisible()
  await page.setViewportSize({ width: 375, height: 812 })
  expect(await modal.locator('main').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
  for (const name of ['Trade routes', 'Supply and prices', 'Regions', 'Rankings', 'Orders and payments']) {
    await modal.getByRole('button', { name, exact: true }).click()
    await expect(modal.locator('main')).toHaveAttribute('aria-busy', 'false')
    if (name === 'Trade routes') await expect(modal.getByLabel('Market', { exact: true })).toHaveValue('Machinery')
    if (name === 'Orders and payments') await expect(modal.getByLabel('Market', { exact: true })).toHaveCount(0)
    expect(await modal.locator('main').evaluate(el => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(1)
    await expectNoDataSources(modal)
  }
  await expect(modal.getByText('Approved budget', { exact: true })).toBeVisible()
  await expect(modal.getByText('Total import cost', { exact: true })).toBeVisible()
  await expect(modal.getByText('Unused budget', { exact: true })).toBeVisible()
  const ratios = await modal.evaluate(dialog => {
    const luminance = color => {
      const [r, g, b] = color.match(/\d+/g).slice(0, 3).map(v => {
        const c = Number(v) / 255
        return c <= .04045 ? c / 12.92 : ((c + .055) / 1.055) ** 2.4
      })
      return .2126 * r + .7152 * g + .0722 * b
    }
    const root = document.documentElement
    const saved = root.getAttribute('data-theme')
    try {
      return ['light', 'dark'].map(theme => {
        root.dataset.theme = theme
        const paper = luminance(getComputedStyle(dialog).backgroundColor)
        const labels = dialog.querySelectorAll('small, .strip div, .strip strong, dt, dd')
        return Math.min(...Array.from(labels, el => {
          const ink = luminance(getComputedStyle(el).color)
          return (Math.max(ink, paper) + .05) / (Math.min(ink, paper) + .05)
        }))
      })
    } finally {
      if (saved) root.dataset.theme = saved
      else root.removeAttribute('data-theme')
    }
  })
  for (const ratio of ratios) expect(ratio).toBeGreaterThanOrEqual(4.5)
  await page.keyboard.press('Escape')
  await expect(modal).not.toBeVisible()
})
