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
    await page.getByRole('button',{name:'Keyboard shortcuts',exact:true}).click()
    const help = page.getByRole('dialog',{name:'Keyboard shortcuts'})
    await expect(help.getByRole('checkbox',{name:'Single-key shortcuts'})).toBeVisible()
    await expect(help.getByText('Pause or resume the shared clock')).toHaveCount(0)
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

test('world overview opens population and conflict rankings with the requested measure', async ({page}) => {
  await page.goto('/')
  const overview = page.getByRole('button', {name:'World overview', exact:true})
  const digest = page.locator('dialog[open] .world-digest')
  const journal = page.locator('dialog.journal')
  for (const [label, key] of [['World population','population'], ['Active conflicts','warCount']]) {
    await overview.click()
    await digest.getByRole('button',{name:new RegExp(label)}).click()
    await expect(digest).toBeHidden()
    await expect(journal.getByLabel('Rank by')).toHaveValue(key)
    await expect(journal.locator('.ranking-table tbody tr').first()).toBeVisible()
    await journal.getByRole('button',{name:'Close journal'}).click()
  }
})

test('watchlist adds by code or local spelling, undoes removal and compares a subset on mobile', async ({page}) => {
  await page.setViewportSize({width:320,height:640})
  await page.addInitScript(() => {
    if (!localStorage.getItem('geo.atlas.v1')) localStorage.setItem('geo.atlas.v1',
      JSON.stringify({language:'cs',scale:125,reduced:true,tourDone:true}))
  })
  await page.goto('/')
  const watch = page.locator('dialog[open] .watchlist')
  const search = watch.getByRole('combobox', {name:'Přidat sledovanou zemi'})
  const rows = watch.locator('.watch-country')
  const open = async () => {
    await page.locator('.rail-trigger').click()
    await page.getByRole('button', {name:'Sledované země',exact:true}).click()
    await expect(search).toBeVisible()
  }
  await open()
  await search.fill('zzz')
  await search.press('Escape')
  await expect(search).toHaveValue('')
  for (const key of ['cesko','svk','pol','USA','JPN','BRA']) {
    await search.fill(key)
    await search.press('Enter')
    await expect(search).toHaveValue('')
  }
  await expect(rows).toHaveCount(6)
  await search.fill('cesko')
  await expect(watch.getByRole('option').first()).toBeDisabled()
  await search.press('Escape')
  await watch.getByRole('button', {name:'Přestat sledovat Česko'}).click()
  await expect(rows).toHaveCount(5)
  await watch.getByRole('button',{name:'Vrátit'}).click()
  await expect(rows).toHaveCount(6)
  await page.reload()
  await open()
  await expect(rows).toHaveCount(6)
  await watch.getByRole('checkbox', {name:'Porovnat Česko'}).check()
  await watch.getByRole('checkbox', {name:'Porovnat Slovensko'}).check()
  expect(await watch.evaluate(node=>node.scrollWidth-node.clientWidth)).toBeLessThanOrEqual(1)
  await watch.getByRole('button',{name:'Porovnat · 2'}).click()
  const heading = page.locator('.comparison-table thead th')
  await expect(heading).toHaveCount(3)
  await expect(heading.nth(1)).toHaveText('Česko')
  await expect(heading.nth(2)).toHaveText('Slovensko')
})

test('mobile settings resize, undo appearance only and step through the tour', async ({page}) => {
  await page.setViewportSize({width:320,height:568})
  await page.addInitScript(()=>localStorage.setItem('geo.atlas.v1', JSON.stringify({
    language:'cs', density:'compact', scale:120, reduced:true, theme:'dark', contrast:true,
    stars:['CZE'], currency:'CZK', ticker:false,
  })))
  await page.goto('/')
  const dialog = page.locator('dialog.desk[open]')
  const button = name => dialog.getByRole('button',{name,exact:true})
  const noOverflow = async () => {
    await expect.poll(()=>dialog.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  }
  await page.locator('.rail-trigger').click()
  await page.locator('.rail').getByRole('button',{name:'Nastavení'}).click()
  await button('Zvětšit text').click()
  await expect(dialog.getByRole('slider')).toHaveValue('125')
  await expect(button('Zvětšit text')).toBeDisabled()
  await noOverflow()
  await button('Obnovit výchozí vzhled').click()
  await expect(page.locator('html')).toHaveAttribute('data-theme','light')
  await expect(dialog.getByRole('slider')).toHaveValue('100')
  await expect(dialog.getByLabel('Přednost sledovaným státům')).toBeDisabled()
  await dialog.getByLabel('Lišta zpráv').check()
  await expect(dialog.getByLabel('Přednost sledovaným státům')).toBeEnabled()
  await button('Vrátit změnu vzhledu').click()
  await expect(page.locator('html')).toHaveAttribute('data-theme','dark')
  await expect(dialog.getByRole('slider')).toHaveValue('125')
  await expect.poll(()=>page.evaluate(()=>JSON.parse(localStorage.getItem('geo.atlas.v1')))).toMatchObject({
    stars:['CZE'],language:'cs',currency:'CZK',density:'compact',contrast:true,ticker:true,reduced:true,
  })
  await button('Rychlý průvodce').click()
  await expect(dialog.locator('.tour-step small')).toHaveText('Krok 1 / 6')
  await button('Další').click()
  await expect(dialog.locator('.tour-step small')).toHaveText('Krok 2 / 6')
  await button('Předchozí').click()
  await button('Vyzkoušet').click()
  await expect(dialog.getByRole('searchbox')).toBeVisible()
  await button('Pokračovat v průvodci').click()
  await expect(dialog.locator('.tour-step small')).toHaveText('Krok 2 / 6')
  const current=dialog.locator('.tour nav [aria-current=step]')
  const position=await current.boundingBox()
  await button('Hrát').click()
  await expect(current).toHaveText('Hrát')
  await expect(dialog.getByRole('heading',{name:'Vstup do vlády'})).toBeVisible()
  expect((await button('Sledovat').boundingBox()).y).toBeCloseTo(position.y,0)
  await expect(dialog.locator('.tour-step small')).toHaveText('Krok 6 / 6')
  await expect(button('Můj stát')).toBeVisible()
  await noOverflow()
  await button('Dokončit').click()
  await expect(dialog).toHaveCount(0)
})

test('quick tour opens rankings and the right entry point for guests, players and archived dates', async ({page}) => {
  test.setTimeout(100_000)
  let guest=true
  let writes=0
  await page.route('**/api/v1/session', route=>guest ? route.fulfill({
    json:{ account:null, providers:[{id:'Google',name:'Google'}], isAdministrator:false, csrfToken:null },
  }) : route.continue())
  page.on('request',req=>{
    if (req.url().includes('/session/sign-in/') || (req.method()!=='GET' && req.url().includes('/api/v1/worlds/'))) writes++
  })
  const tour=page.locator('dialog.desk[open]')
  const guide=page.locator('.rail').getByRole('button',{name:'Quick tour',exact:true})
  const step = name=>tour.getByRole('button',{name,exact:true})
  await page.goto('/')
  await guide.click()
  await step('Compare').click()
  await expect.poll(()=>tour.locator('.tour nav button').evaluateAll(items=>{
    const active=items.find(b=>b.hasAttribute('aria-current'))
    return getComputedStyle(active).borderBottomColor!==getComputedStyle(items[0]).borderBottomColor
  })).toBe(true)
  await step('Open rankings').click()
  const journal=page.locator('dialog.journal')
  await expect(journal.getByLabel('Rank by')).toBeVisible()
  await journal.getByRole('button',{name:'Close journal'}).click()
  await page.locator('.rail-continue').click()
  await expect(tour.locator('.tour nav [aria-current=step]')).toHaveText('News')
  await step('Play').click()
  await step('Sign in').click()
  const account=page.locator('.account-dialog')
  await expect(account.getByRole('link',{name:'Continue with Google'})).toBeVisible()
  await account.getByRole('button',{name:'Continue as guest'}).click()
  await page.getByLabel('Saved snapshot').selectOption('2000-01-01')
  await guide.click()
  await step('Play').click()
  await expect(step('Sign in')).toHaveCount(0)
  await step('Return to live').click()
  await expect(page.getByLabel('Saved snapshot')).toHaveValue('')
  guest=false
  await page.reload()
  await expect(page.locator('.my-state')).toBeVisible()
  await guide.click()
  await step('Play').click()
  await step('My state').click()
  await expect(page.locator('dialog.state-panel')).toBeVisible()
  await expect(account).not.toBeVisible()
  expect(writes).toBe(0)
})

test('browsing multiple snapshot dates keeps the live world until explicitly opened', async ({page}) => {
  await page.setViewportSize({width:320,height:600})
  await page.route('**/worlds/world-2000/history',route=>route.fulfill({json:['2000-03-01','2000-01-01','2000-02-01']}))
  await page.goto('/')
  const dialog = page.locator('dialog.desk[open]')
  const saved = page.getByLabel('Saved snapshot',{exact:true})
  const dates = dialog.getByLabel('Snapshot date',{exact:true})
  await page.locator('.rail-trigger').click()
  await page.locator('.rail').getByRole('button',{name:'Time machine'}).click()
  await expect(dates).toHaveValue('2000-03-01')
  await dates.selectOption('2000-02-01')
  await expect(dialog.getByRole('slider')).toHaveAttribute('aria-valuetext','1 February 2000')
  await dialog.getByRole('button',{name:'Previous snapshot'}).click()
  await expect(dates).toHaveValue('2000-01-01')
  await expect(dialog.getByRole('button',{name:'Previous snapshot'})).toBeDisabled()
  await dialog.getByRole('slider').press('ArrowRight')
  await expect(dates).toHaveValue('2000-02-01')
  await dialog.getByRole('button',{name:'Next snapshot'}).click()
  await expect(dates).toHaveValue('2000-03-01')
  await expect(saved).toHaveValue('')
  expect(await dialog.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await dates.selectOption('2000-01-01')
  await dialog.getByRole('button',{name:'View snapshot'}).click()
  await expect(saved).toHaveValue('2000-01-01')
})
