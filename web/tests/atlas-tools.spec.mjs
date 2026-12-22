import { test, expect } from '@playwright/test'
import { fixtureSignIn } from './identity-fixture.mjs'

test('observer tools link countries, charts, rankings and archived data without changing time', async ({page})=>{
  test.setTimeout(150000)
  const errors=[]
  page.on('pageerror', e=>errors.push(e.message))
  const button = name=>page.getByRole('button',{name,exact:true})
  const modal = page.locator('dialog.desk[open]')
  await page.goto('/')
  await expect(button('Preferences')).toBeVisible()
  await button('Preferences').click()
  await expect(modal.getByText('Pause on new reports')).toBeVisible()
  await expect(modal.locator('header small')).toHaveText('Geopolitician')
  await page.keyboard.press('Escape')
  await page.keyboard.press('Control+k')
  const query = modal.getByRole('searchbox')
  await query.fill('Cesko')
  await modal.getByText('Czechia',{exact:true}).click()
  await button('Follow country · Czechia').click()
  await expect(page.getByTestId('simulation-date')).toHaveText('1 January 2000')
  await expect(page.locator('.territory-header')).not.toContainText('1 January 2000')
  await expect(button('Follow country · Czechia')).toHaveAttribute('aria-pressed','true')
  await page.getByText('Trends and global ranks',{exact:true}).click()
  await page.locator('.pulse .data-tile').first().click()
  await expect(page.getByLabel('Chart period')).toBeVisible()
  await button('Close journal').click()
  await button('Close details').click()
  await button('Watchlist').click()
  await expect(modal.getByRole('button',{name:/^Czechia/})).toBeVisible()
  await page.keyboard.press('Escape')
  await button('World overview').click()
  await expect(modal.getByText('World population')).toBeVisible()
  await page.keyboard.press('Escape')
  await button('Map layers').click()
  await page.locator('.layer-preset select').selectOption('crises')
  await expect(page.getByLabel('Map indicator',{exact:true}).locator('option:checked')).toHaveText('Crisis pressure')
  await page.locator('.layer-preset select').selectOption('climate')
  await page.locator('.map-layers > summary').click()
  await expect(page.getByLabel('Map indicator',{exact:true})).toHaveValue('thematic')
  await button('Rankings').click()
  await button('More filters').click()
  await page.getByLabel('Continent',{exact:true}).selectOption('Europe')
  await page.getByLabel('Opening membership',{exact:true}).selectOption('EU')
  await expect(page.getByRole('table',{name:'Country rankings'}).locator('tbody tr')).toHaveCount(15)
  await button('Map this indicator').click()
  await expect(page.getByLabel('Map indicator',{exact:true}).locator('option:checked')).toHaveText('GDP')
  await button('Time machine').click()
  await button('View snapshot').click()
  await expect(page.getByTestId('simulation-date')).toHaveText('1 January 2000')
  await button('Preferences').click()
  await expect(modal.getByText('Pause on new reports')).toHaveCount(0)
  await expect(modal.locator('header small')).toContainText('2000-01-01')
  await modal.getByLabel('Language').selectOption('cs')
  await expect(modal.getByRole('heading',{name:'Nastavení'})).toBeVisible()
  await modal.getByLabel('Motiv').selectOption('light')
  await page.keyboard.press('Escape')
  await expect(button('Zpět do současnosti')).toBeVisible()
  await page.reload()
  await expect(button('Nastavení')).toBeVisible()
  await expect(page.locator('html')).toHaveAttribute('data-theme','light')
  expect(errors).toEqual([])
})

test('observer without administrator rights has no pause triggers',async ({browser,baseURL})=>{
  test.setTimeout(90000)
  const context = await browser.newContext({baseURL, storageState:{cookies:[],origins:[]}})
  try {
    await fixtureSignIn(context.request,'reader')
    const page=await context.newPage()
    let commands=0
    page.on('request',r=>{if(r.url().endsWith('/commands')) commands++})
    await page.goto('/')
    await page.getByRole('button',{name:'Preferences',exact:true}).click()
    await expect(page.getByText('Pause on new reports')).toHaveCount(0)
    await page.keyboard.press('Escape')
    await page.locator('body').press('Space')
    await expect(page.getByLabel('Simulation speed')).toHaveCount(0)
    await expect(page.getByRole('button',{name:/^(Play|Pause|Pause world)$/})).toHaveCount(0)
    expect(commands).toBe(0)
  } finally { await context.close() }
})

test('administrator can opt into pausing only on a new report at the selected priority', async ({page}) => {
  test.setTimeout(90000)
  const commands = []
  let day = 1
  await page.route(/\/api\/v1\/worlds\/world-2000(?:\?.*)?$/, async route => {
    const response = await route.fetch()
    const state = await response.json()
    state.paused = false
    state.date = '2000-01-0' + day
    state.events = [{
      id: 'report-' + day, type: day === 2 ? 'opinion_crisis' : 'war_opened',
      partnerCountryId: 'SVK',
      title: 'Test report ' + day, explanation: 'Fixture', date: state.date,
      countryId: 'CZE', regionId: null, causeId: null,
    }]
    await route.fulfill({ json:state })
  })
  await page.route('**/world-2000/commands', async route => {
    commands.push(route.request().postDataJSON().kind)
    await route.fulfill({ json:{} })
  })
  await page.goto('/')
  await page.getByRole('button',{name:'Preferences',exact:true}).click()
  const threshold = page.getByLabel('Pause on new reports')
  await expect(threshold).toHaveValue('5')
  await threshold.selectOption('4')
  await page.keyboard.press('Escape')
  day = 2
  await expect(page.getByTestId('simulation-date')).toHaveText('2 January 2000')
  expect(commands).toEqual([])
  day = 3
  await expect.poll(()=>commands).toEqual(['pause'])
  // The pause command triggers a final snapshot fetch before the page closes.
  await page.unrouteAll({ behavior: 'wait' })
})
