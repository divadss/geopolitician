// Compare with the pre-tiling MapLibre GeoJSON source in tile coordinates.
// A byte comparison checks geometry, winding, feature order, tags and buffer.
import { readFileSync } from 'node:fs'
import { GeoJSONVT } from '@maplibre/geojson-vt'
import { fromGeojsonVt } from '@maplibre/vt-pbf'
import assert from 'node:assert/strict'

import { flagFiles, sprites } from './flags.mjs'
import { openingRegionalTotals } from '../scripts/opening-regional-totals.mjs'

// Check the published atlas against the scenario before launching the browser suite.
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const totals = openingRegionalTotals(read('../data/scenarios/00-world.json'), read('../data/catalogs/world-2000-profile.json'))
const atlas = read('dist/maps/atlas.json')
assert.deepEqual(new Set(atlas.countries.map(country => country.id)), new Set(totals.keys()))
for (const country of atlas.countries) {
  const opening = totals.get(country.id)
  for (const [field, expected] of Object.entries({
    population: opening.population, areaKm2: opening.areaKm2, gdpPerCapita: opening.annualOutputUsd / opening.population,
  })) {
    assert.equal(country[field], expected, `Stale opening atlas value for ${country.id}.${field}`)
  }
}
console.log(`Opening atlas totals matched ${totals.size} governments.`)

for (const sprite of sprites) {
  for (const [file, svg] of flagFiles(sprite))
    assert.equal(readFileSync('dist/flags/' + sprite + '/' + file, 'utf8'), svg)
}
const fixtures = [[14.43,50.08],[14.25,50],[179,-17.5],[-179.99,-16.5],[16.65,58.4],
  [12,47],[138,36],[0,0],[0,51.5],[180-1e-8,66],[105,10],[-52,-3],[-122,47],[4.4,51.6]]
const encode = tile => tile?.features.length
  ? Buffer.from(fromGeojsonVt({atlas:tile},{version:2,extent:8192})) : Buffer.alloc(0)
let checked=0
for (const name of ['countries','regions','rivers']) {
  const options = {buffer:2048,extent:8192,maxZoom:18,tolerance:name==='rivers'?8:0,updateable:true}
  const index = new GeoJSONVT(JSON.parse(readFileSync('public/maps/'+name+'.geojson')),options)
  const root='dist/maps/tiles/'+name+'/'
  const compare=(z,x,y,actual)=>{
    assert.ok(encode(index.getTile(z,x,y)).equals(actual), 'Geometry changed in '+[name,z,x,y].join('/'))
    checked++
  }
  for(let z=0;z<=5;z++) for(let x=0;x<2**z;x++) for(let y=0;y<2**z;y++)
    compare(z,x,y,readFileSync(root+[z,x,y].join('-')+'.pbf'))
  for (const [lng,lat] of fixtures) {
    const cache=new Map()
    for (let z=6;z<=13;z++) {
      const col=Math.floor((lng/360+.5)*2**z)
      const row=Math.floor((.5-Math.asinh(Math.tan(Math.PI*lat/180))/(2*Math.PI))*2**z)
      for (const x of [col,(col+1)%2**z]) for (const y of [row,row+1]) {
        const path=root+'detail-'+(x>>(z-3))+'-'+(y>>(z-3))+'.json'
        if (!cache.has(path)) cache.set(path,new GeoJSONVT(JSON.parse(readFileSync(path)),options))
        compare(z,x,y,encode(cache.get(path).getTile(z,x,y)))
      }
    }
  }
}
console.log(checked+' vector tiles matched the original geometry.')
