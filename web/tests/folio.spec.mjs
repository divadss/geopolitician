import { test, expect } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { seatIndex, nationalSeats } from '../src/capital-places.ts'
import { contrastPalette } from '../src/adjacency.ts'
import { politicalRgb } from '../src/political-palette.ts'

// CIE76 distance on paper in D65, also screening for common red/green
// deficiencies. The two full-severity Machado matrices act on linear RGB.
const deutan = [[.367322,.860646,-.227968],[.280085,.672501,.047413],[-.011820,.042940,.968881]]
const protan = [[.152286,1.052583,-.204868],[.114503,.786281,.099216],[-.003882,-.048116,1.051998]]
const distance = (a,b) => Math.hypot(...a.map((v,i)=>v-b[i]))
function lab(rgb,matrix) {
  const linear = rgb.map(n=>n/255).map(v=>v<=.04045 ? v/12.92 : ((v+.055)/1.055)**2.4)
  const [r,g,b] = matrix ? matrix.map(row=>Math.max(0,Math.min(1,row.reduce((s,n,i)=>s+n*linear[i],0)))) : linear
  const f = v=>v>216/24389 ? Math.cbrt(v) : (841/108)*v+4/29
  const x = f((.4124*r+.3576*g+.1805*b)/.95047)
  const y = f(.2126*r+.7152*g+.0722*b)
  const z = f((.0193*r+.1192*g+.9505*b)/1.08883)
  return [116*y-16,500*(x-y),200*(y-z)]
}

test('capital labels follow retained seats, including countries with multiple seats', () => {
  const { features } = JSON.parse(readFileSync(new URL('../public/maps/regions.geojson', import.meta.url), 'utf8'))
  const index = seatIndex(features)
  const regions = (...ids) => ids.map(id => ({ id }))
  expect(nationalSeats(index, 'CZE', regions('CZ-10', 'DE-BE'))).toEqual(['Prague'])
  expect(nationalSeats(index, 'CZE', regions('DE-BE'))).toEqual([])
  expect(nationalSeats(index, 'DEU', regions('DE-BE'))).toEqual(['Berlin'])
  expect(nationalSeats(index, 'ZAF', regions('ZA-FS', 'ZA-GT', 'ZA-WC'))).toHaveLength(3)
  expect(nationalSeats(index, 'NEW', regions('CZ-10'))).toEqual([])
})

test('all shared political edges have separated paper inks', () => {
  const edges=new Map()
  const neighbours=new Set()
  const atlas=JSON.parse(readFileSync(new URL('../public/maps/countries.geojson',import.meta.url),'utf8'))
  for (const {geometry,properties} of atlas.features) {
    const ink=politicalRgb(properties.color)
    for (const ring of geometry.type==='Polygon'?geometry.coordinates:geometry.coordinates.flat()) {
      for(let i=1;i<ring.length;i++){
        const edge=[ring[i-1].join(','),ring[i].join(',')].sort().join('/')
        const other=edges.get(edge)
        if(!other)edges.set(edge,{ink,id:properties.id})
        else if(other.id!==properties.id){
          const pair=[properties.id,other.id].sort().join(' / ')
          if(neighbours.has(pair))continue
          neighbours.add(pair)
          expect(distance(ink,other.ink),pair).toBeGreaterThanOrEqual(60)
          expect(distance(lab(ink),lab(other.ink)),pair).toBeGreaterThanOrEqual(21)
          for(const matrix of [deutan,protan]){
            expect(distance(lab(ink,matrix),lab(other.ink,matrix)),pair).toBeGreaterThanOrEqual(9)
          }
        }
      }
    }
  }
  expect(neighbours.size).toBeGreaterThanOrEqual(315)
})

test('install manifest references local application icons',async({request})=>{
  const result=await request.get('/manifest.json')
  expect(result.ok()).toBe(true)
  const manifest=await result.json()
  expect(manifest.display).toBe('standalone')
  for(const icon of manifest.icons){
    const r=await request.get(icon.src)
    expect(r.headers()['content-type']).toContain('image/png')
    const bytes=await r.body()
    expect(bytes.readUInt32BE(16)+'x'+bytes.readUInt32BE(20)).toBe(icon.sizes)
  }
})

test('transfers assign distinct inks to the new neighbours without changing unrelated countries',()=>{
  const base=new Map([['A','#d19a8c'],['B','#d19a8c'],['C','#9adbaf'],['D','#34678e']])
  const borders=new Map([['B',new Set(['A'])],['X',new Set(['B','A'])]])
  const changes=contrastPalette(base,borders,['X','B'])
  expect([...changes.keys()]).toEqual(['B','X'])
  expect(new Set([...changes.values(),base.get('A')]).size).toBe(3)
  expect(changes).toEqual(contrastPalette(base,borders,['B','X']))
})

for (const [width,height,theme] of [[1440,900,'light'],[390,844,'dark']]) {
  test('atlas and country ledger fit the viewport at '+width,async ({page},info)=>{
    test.setTimeout(120000)
    const errors=[]
    page.on('pageerror',err=>errors.push(err.message))
    await page.setViewportSize({width,height})
    await page.addInitScript(theme=>localStorage.setItem('geo.atlas.v1',JSON.stringify({theme,language:'cs',tourDone:true,reduced:true})),theme)
    await page.goto('/')
    await expect(page.locator('.map-canvas')).toBeVisible()
    await expect(page.locator('.map-error')).toHaveCount(0)
    const check=async (name,selector)=>{
      const panel=page.locator(selector).first()
      await expect(panel).toBeVisible()
      const box=await panel.boundingBox()
      expect(box.x).toBeGreaterThanOrEqual(-1)
      expect(box.x+box.width).toBeLessThanOrEqual(width+1)
      expect(await panel.evaluate(el=>el.scrollWidth-el.clientWidth)).toBeLessThanOrEqual(2)
      if(process.env.WORLDSIM_GUI_SHOTS){
        await info.attach(name,{body:await page.screenshot({animations:'disabled'}),contentType:'image/png'})
      }
    }
    await check('atlas','.timeline')
    await page.locator('select.country-picker').selectOption('CZE')
    await expect(page.locator('.ledger-strip')).toBeVisible({timeout:30000})
    await check('overview','.territory-body')
    const inset=page.locator('.country-id')
    await expect(inset).toBeVisible()
    expect(await inset.evaluate(el=>{
      const svg=el.querySelector('svg').getBoundingClientRect()
      const text=el.lastElementChild.getBoundingClientRect()
      return svg.right<=text.left+1
    })).toBe(true)
    const memberships = inset.locator('details')
    await memberships.getByText('Členství',{exact:true}).click()
    const un = memberships.getByRole('listitem').filter({ hasText:'Organizace spojených národů' })
    await expect(un.locator('time')).toHaveAttribute('datetime','1993-01-19')
    await expect(memberships).not.toContainText('United Nations')
    await check('memberships','.country-id')
    await memberships.getByText('Členství',{exact:true}).click()
    const sheet=page.locator('.territory-navigation')
    await page.mouse.move(0,0)
    const baseline=await sheet.screenshot({animations:'disabled'})
    await info.attach('Navigation '+theme,{body:baseline,contentType:'image/png'})
    await page.locator('.find-section').click()
    await page.locator('.chapter-query').fill('porovnat')
    await expect(page.locator('.section-hits button').first()).toBeVisible()
    await page.locator('.chapter-query').press('Escape')
    await page.mouse.move(0,0)
    const restored=await sheet.screenshot({animations:'disabled'})
    expect(restored.equals(baseline),'stable navigation after search').toBe(true)
    await page.locator('.compare-folio summary').click()
    await expect(page.locator('.compare-folio table')).toBeVisible({timeout:20000})
    await expect(page.locator('.compare-folio option[value="near"]')).toHaveCount(1)
    await page.locator('.compare-folio select').first().selectOption('JPN')
    await expect(page.locator('.compare-folio table')).toContainText('Japonsko')
    await check('compare','.compare-folio')
    await page.locator('.territory-navigation').getByRole('button',{name:'Ekonomika',exact:true}).click()
    await expect(page.locator('.treasury')).toBeVisible()
    await check('treasury','.territory-body')
    expect(errors).toEqual([])
  })
}
