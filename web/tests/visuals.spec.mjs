import { test, expect } from '@playwright/test'
import { partyIndices, seating, seatPaths } from '../src/visual/seating.ts'
import { samples, linePath } from '../src/visual/history.ts'
import { selectCountryOverview } from './territory-fixture.mjs'

test('seat arcs match group totals, stay separate and fit the chamber', () => {
  for (const n of [1, 2, 7, 15, 30, 81, 200, 435, 650, 2979, 5000]) {
    const points = seating(n)
    const paths = seatPaths([{ id:'a', name:'A', seats:n-1 }, { id:'b', name:'B', seats:1 }], n)
    expect(points).toHaveLength(n)
    expect(paths[0].d.match(/M/g) ?? []).toHaveLength(n-1)
    expect(paths[1].d.match(/M/g)).toHaveLength(1)
    const radius = Number(paths[1].d.match(/a([\d.]+),/)[1])
    const sorted = points.sort((a,b) => a.x - b.x)
    const collision = sorted.some(({x,y},i) => {
      if(x<radius || y<radius || x>500-radius || y>260-radius) return true
      for(let j=i+1; j<n && sorted[j].x-x < 2*radius; j++) {
        if(Math.hypot(sorted[j].x-x,sorted[j].y-y) < 2*radius) return true
      }
      return false
    })
    expect(collision, String(n)).toBe(false)
  }
  expect(seating(0)).toEqual([])
  expect(seating(5001)).toEqual([])
})

test('party colours are independent of input order and vacancies', () => {
  const ids = Array.from({length: 34}, (_,i) => 'group-'+i)
  const palette = partyIndices(ids)
  expect(partyIndices([...ids,'vacant'].reverse())).toEqual(palette)
  expect(new Set(palette.values()).size).toBe(ids.length)
})

test('history leaves missing series blank and renders flat observations', () => {
  const row = {history:[{population:5},{population:5}]}
  expect(samples(row,'population')).toEqual([5,5])
  expect(linePath(samples(row,'population'))).toBe('2,13 74,13')
  expect(samples(row,'gdp')).toEqual([])
})

test('parliament is usable before the first close and coalition trials stay local', async ({page}) => {
  test.setTimeout(90_000)
  await page.setViewportSize({width:375,height:812})
  await page.goto('/')
  await selectCountryOverview(page,'CZE')
  await page.locator('.territory-navigation').getByRole('button',{name:'Politics',exact:true}).click()
  const chamber = page.locator('.atlas-viz:has(.bench)').first()
  await chamber.locator('xpath=ancestor::details[1]/summary').click()
  await expect(chamber.locator('.seating text').first()).toHaveText('200')
  await expect(chamber.locator('.readout b')).toContainText('74 / 200')
  await chamber.getByRole('button',{name:'Try a coalition'}).click()
  await chamber.locator('.bench').filter({hasText:'Freedom Union'}).click()
  await expect(chamber.locator('.readout b')).toContainText('93 / 200')
  await chamber.getByRole('button',{name:'Expand chart'}).click()
  const dialog = page.locator('dialog.viz-dialog[open]')
  await expect(dialog).toBeVisible()
  expect(await dialog.evaluate(el => el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(1)
  await dialog.getByRole('button',{name:'Table',exact:true}).click()
  await expect(dialog.locator('.bench')).toHaveCount(5)
  await expect(dialog.locator('svg.seating')).toHaveCount(0)
  await page.keyboard.press('Escape')
  await expect(dialog).toHaveCount(0)
  await chamber.getByRole('button',{name:'Seats',exact:true}).click()
  await expect(chamber.locator('.readout b')).toContainText('74 / 200')
})
