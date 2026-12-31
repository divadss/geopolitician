import { expect, test } from '@playwright/test'
import { effectScope, nextTick, ref } from 'vue'
import { useAtlas } from '../src/observer/atlas.ts'
import { indicators } from '../src/rankings.ts'
import { chartMetric } from '../src/observer/trend-metrics.ts'

test('the atlas follows extra revisions on a second observer without fetching on each ordinary day', async () => {
  const scope = effectScope()
  const original = globalThis.fetch
  const world = ref({ branchId:'live', date:'2000-02-01', revision:31, historical:false, countries:[] })
  const lens = ref('gdp')
  let reads = 0
  globalThis.fetch = async path => {
    reads++
    const revision = world.value.revision
    const body = path.includes('rankings') ? { date:world.value.date, rows:[{id:'CZE', gdp:revision}] }
      : { relationships:[{countryId:'SVK', towardPartner:revision}] }
    return { ok:true, json:async () => body }
  }
  try {
    const atlas = scope.run(() => useAtlas(world, ref('world-2000'), ref(''), ref('CZE'), lens))
    lens.value = 'relations'
    await expect.poll(() => atlas.theme.value.values.get('SVK')).toBe(31)
    expect(atlas.rows.value[0].gdp).toBe(31)
    world.value = {...world.value, date:'2000-02-02', revision:32}
    await nextTick()
    expect(reads).toBe(2)
    world.value = {...world.value, revision:33}
    await expect.poll(() => atlas.theme.value.values.get('SVK')).toBe(33)
    expect(atlas.rows.value[0].gdp).toBe(33)
    expect(reads).toBe(4)
  } finally {
    scope.stop()
    globalThis.fetch = original
  }
})

test('ranking trend actions preserve each supported measure and reject unsupported ones', () => {
  const identity = ['population', 'populationGrowth', 'perCapita', 'annualGdp', 'gdp', 'realGdp',
    'growth', 'inflation', 'employment', 'support', 'births', 'deaths']
  const aliases = { debt: 'debtUsd', energy: 'energyCoverage', migration: 'netMigration', foodShortfall: 'shortfall' }
  for (const key of Object.keys(indicators)) {
    const expected = identity.includes(key) ? key : aliases[key]
    expect(chartMetric(key), key).toBe(expected)
    const federal = ['employment', 'support', 'inflation', 'foodShortfall', 'energy'].includes(key) ? undefined : expected
    expect(chartMetric(key, true), key).toBe(federal)
  }
})

test('localized federation names and new states use opening geography and stable ids', async ({page}) => {
  test.setTimeout(90000)
  await page.addInitScript(() => localStorage.setItem('geo.atlas.v1', JSON.stringify({language:'cs', tourDone:true})))
  await page.route('**/world-2000/rankings', async route => {
    const result = await (await route.fetch()).json()
    const base = result.rows.find(c => c.id === 'CZE')
    result.rows = [
      { ...base, id:'CAT', name:'Catalonia', flag:'cat', openingTerritories:['ESP'] },
      { ...base, id:'CSK', name:'Czechoslovakia', flag:'cz', chair:'CZE', members:['CZE','SVK'] },
      { ...base, id:'USE', name:'United States of Europe', flag:'eu', chair:'DEU', members:['DEU','FRA'] },
    ]
    await route.fulfill({ json:result })
  })
  await page.goto('/')
  await page.getByRole('button', {name:'Žebříčky', exact:true}).click()
  const modal = page.locator('dialog[open] .ranking')
  await modal.getByRole('button', { name: 'Další filtry' }).click()
  await modal.locator('select').filter({ has:page.locator('option[value="Europe"]') }).selectOption('Europe')
  const rows = modal.locator('tbody tr')
  await expect(rows).toHaveCount(3)
  for (const name of ['Katalánsko','Československo','Spojené státy evropské'])
    await expect(modal.getByRole('button',{name, exact:true})).toBeVisible()
  await rows.nth(0).getByRole('checkbox').check()
  await rows.nth(1).getByRole('checkbox').check()
  const metric = modal.locator('select').filter({ has:page.locator('option[value="generation"]') })
  await metric.selectOption('generation')
  const fallback = modal.locator('.alternative-trends summary')
  await expect(fallback).toHaveText('Vývoj HDP a populace')
  await fallback.press('Enter')
  await expect(modal.getByRole('button', {name:'Vývoj HDP', exact:true})).toBeVisible()
  await expect(modal.getByRole('button', {name:'Vývoj populace', exact:true})).toBeVisible()
  await metric.selectOption('population')
  await expect(fallback).toHaveCount(0)
  await expect(modal.getByRole('button', {name:'Porovnat vývoj', exact:true})).toBeVisible()
})

test('trade and defense overlay distinguishes bilateral protection and joint membership', async () => {
  const scope = effectScope()
  const original = globalThis.fetch
  const countries = ['CZE', 'SVK', 'POL', 'DEU', 'ITA', 'AUT', 'HRV'].map(id => ({ id, name: id }))
  const world = ref({ branchId: 'live', date: '2000-02-01', revision: 31, historical: false, countries })
  const country = ref('CZE')
  globalThis.fetch = async path => {
    const body = path.includes('rankings') ? { date: world.value.date, rows: [] }
      : { countryId: country.value, economy: ['POL', 'SVK'], defense: ['POL', 'DEU'], talks: ['AUT', 'DEU'], frozen: ['HRV'] }
    return { ok: true, json: async () => body }
  }
  try {
    const atlas = scope.run(() => useAtlas(world, ref('world-2000'), ref(''), country, ref('blocs')))
    await expect.poll(() => [...atlas.theme.value.values.values()]).toEqual([5, 2, 4, 3, 0, 1, 6])
    expect(atlas.theme.value.display.get('DEU')).toBe('Defense pact · Treaty negotiations')
    expect(new Set(atlas.theme.value.colors).size).toBe(7)
    country.value = undefined
    await nextTick()
    expect(atlas.theme.value.values.size).toBe(0)
  } finally {
    scope.stop()
    globalThis.fetch = original
  }
})

test('territorial changes distinguish a suspended district from countrywide negotiation', async () => {
  const scope = effectScope()
  const original = globalThis.fetch
  const countries = ['CZE', 'POL', 'SVK', 'DEU'].map(id => ({ id, name: id }))
  const world = ref({ branchId: 'live', date: '2000-02-01', revision: 31, historical: false, countries,
    constitution: {
      states: [], federations: [],
      processes: [
        { id: 'TEST', name: 'Initiative', members: ['CZE', 'SVK'], regions: [], stage: 'Negotiations' },
        { id: 'TEST2', name: 'Other', members: ['DEU'], regions: ['DE-HE'], stage: 'Rejected' },
      ],
      order: { governments: [], ballots: [{ region: 'CZ-71', name: 'Olomouc', parent: 'CZE', recipient: 'POL', stage: 'Certified',
        interrupted: '2000-02-01', reason: 'Fighting continues' }] },
    },
  })
  globalThis.fetch = async () => ({ ok: true, json: async () => ({ date: world.value.date, rows: [] }) })
  try {
    const atlas = scope.run(() => useAtlas(world, ref('world-2000'), ref(''), ref('CZE'), ref('borders')))
    const result = () => atlas.theme.value
    expect(result().values.size).toBe(3)
    expect(result().values.get('CZE')).toBe(6)
    expect(result().regional.values.get('CZE')).toBe(2)
    expect(result().regional.values.has('POL')).toBe(false)
    expect(result().regional.values.get('CZ-71')).toBe(6)
    expect(result().regional.display.get('CZ-71')).toContain('Fighting continues')
    expect(result().regional.values.has('DE-HE')).toBe(false)
    const ballot = world.value.constitution.order.ballots[0]
    ballot.interrupted = null
    ballot.reason = null
    expect(result().regional.values.get('CZ-71')).toBe(4)
    ballot.stage = 'Rejected'
    expect(result().regional.values.has('CZ-71')).toBe(false)
    expect(result().values.get('CZE')).toBe(2)
    expect(result().values.has('POL')).toBe(false)
    expect(new Set(result().colors).size).toBe(result().legend.length)
  } finally {
    scope.stop()
    globalThis.fetch = original
  }
})
