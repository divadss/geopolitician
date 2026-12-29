// Check the overview against the original coordinates, then compare the
// tile encodings including geometry, winding, feature order, tags and buffer.
import { readFileSync } from 'node:fs'
import { GeoJSONVT } from '@maplibre/geojson-vt'
import { fromGeojsonVt } from '@maplibre/vt-pbf'
import assert from 'node:assert/strict'

import { flagFiles, sprites } from './flags.mjs'
import { exteriorEdges, neighborsOf, ringContains } from '../scripts/atlas-topology.mjs'
import { displayLab, nearbyCountries } from '../scripts/political-colors.mjs'
import { openingRegionalTotals } from '../scripts/opening-regional-totals.mjs'
import { settlementFeatures } from '../scripts/prepare-places.mjs'
import { overviewGeometry } from './overview-geometry.mjs'
import { regionGeometry } from './region-geometry.mjs'
import { territoryAnchors } from './territory-anchors.mjs'
import { encodeTile } from './src/atlas-tile.ts'
import { frontAxis, frontRegion, lakeIndex, onLand, polygons } from './src/map-overlays.ts'
import { frontSurface } from './src/front-surface.ts'
import { changedBorders, holdings } from './src/state-borders.ts'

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
const fixtures = [[13.69,49.68],[14.43,50.08],[14.25,50],[179,-17.5],[-179.99,-16.5],[16.65,58.4],
  [12,47],[138,36],[0,0],[0,51.5],[180-1e-8,66],[105,10],[-52,-3],[-122,47],[4.4,51.6]]
const encode = (tile, name = 'atlas') => tile?.features.length
  ? Buffer.from(fromGeojsonVt({[name]:tile},{version:2,extent:8192})) : Buffer.alloc(0)
let checked=0
const source = read('public/maps/regions.geojson')
const land = [read('public/maps/countries.geojson'), regionGeometry(source)]
function checkPoliticalColors(countries) {
  const colors = new Map(countries.map(({ properties: { id, color } }) => [id, displayLab(color)]))
  const borders = neighborsOf(countries)
  const nearby = nearbyCountries(countries)
  assert.ok(nearby.get('CHN').has('KOR'), 'Missing proximity across the Yellow Sea')
  for (const [id, lab] of colors) for (const [other, second] of colors) {
    if (id >= other) continue
    const distance = Math.hypot(...lab.map((value, i) => value - second[i]))
    const minimum = borders.get(id).has(other) ? 0.08 : nearby.get(id).has(other) ? 0.05 : 0.01
    assert.ok(distance >= minimum, 'Similar political fills for ' + id + ' and ' + other)
  }
  console.log('Verified political fill contrast for ' + colors.size + ' countries.')
}
checkPoliticalColors(land[0].features)
assert.deepEqual(land[1], read('dist/maps/regions.geojson'))
const anchors = territoryAnchors(land[1])
const rings = geometry => geometry.type === 'Polygon' ? geometry.coordinates : geometry.coordinates.flat()

// Verify the display copy against the survey, independently of tile encoding.
const markers = read('../data/inputs/czech-cadastres-2015.geojson').features.map(f => f.properties.referencePoint)
const contains = (geometry, point) => polygons(geometry).some(([outer, ...holes]) =>
  ringContains(outer, ...point) && !holes.some(ring => ringContains(ring, ...point)))

function checkSettlements(path, countries, regions) {
  const load = name => read('dist/maps/' + path + name + '.geojson').features
  const places = load('places')
  const areas = new Map(regions.map(f => [f.properties.id, f]))
  const states = new Map(countries.map(f => [f.properties.id, f.geometry]))
  const water = path ? [] : lakeIndex([...load('lakes'), ...load('regional-lakes')])
  if (!path) assert.deepEqual(places, settlementFeatures(source.features), 'Rebuild with node scripts/prepare-places.mjs')
  assert.deepEqual(new Set(places.map(f => f.properties.id)), new Set(areas.keys()))
  const names = new Set(), anchors = new Set()
  for (const { properties: p, geometry } of places) {
    const key = p.id + '|' + p.name
    const region = areas.get(p.id)
    const point = geometry.coordinates
    assert.equal(geometry.type, 'Point')
    assert.equal(p.territory, region.properties.name)
    assert.ok(!names.has(key) && !anchors.has(point.join()), 'Duplicate settlement ' + key)
    names.add(key)
    anchors.add(point.join())
    assert.ok(contains(region.geometry, point) && contains(states.get(region.properties.countryId), point),
      'Settlement outside its territory ' + key)
    const [x, y] = point
    assert.ok(!water.some(lake => lake.west <= x && x <= lake.east && lake.south <= y && y <= lake.north &&
      contains({ type: 'Polygon', coordinates: lake.rings }, point)), 'Settlement in water ' + key)
  }
  console.log('Verified ' + places.length + ' settlements in all ' + areas.size + ' regions.')
}
checkSettlements('', land[0].features, land[1].features)
checkSettlements('fiction/', read('dist/maps/fiction/countries.geojson').features, read('dist/maps/fiction/regions.geojson').features)

for (const [i, feature] of land[1].features.entries()) {
  const original = source.features[i]
  const id = original.properties.id
  assert.deepEqual(feature.properties, original.properties)
  const lines = rings(feature.geometry)
  assert.equal(lines.length, rings(original.geometry).length, id)
  for (const ring of lines) {
    assert.ok(ring.length >= 4, id)
    assert.deepEqual(ring[0], ring.at(-1), id)
    if (ring.length <= 16) continue
    const short = ring.slice(1).map(([x, y], j) => {
      const [u, v] = ring[j]
      return 111 * Math.hypot((x - u) * Math.cos((y + v) * Math.PI / 360), y - v) < 1
    })
    let run = 0
    for (const edge of short.concat(short.slice(0, 15))) {
      run = edge ? run + 1 : 0
      assert.ok(run < 16, 'Dense survey detail in ' + id)
    }
  }
  if (feature === original) continue
  for (const point of markers)
    assert.equal(contains(feature.geometry, point), contains(original.geometry, point), 'Moved survey point in ' + id)
}

// The borders of all starting states must be reproducible from the same
// arcs that will be redrawn after a transfer. In a single union only the
// outer edges may remain. Full separation must preserve every shared edge.
function checkBorders(countries, regions) {
  const files = new Map(countries.map(c => {
    const id = c.properties.id
    return [id, read('dist/maps/tiles/borders/' + id + '.json')]
  }))
  const regionShapes = regions.filter(r => files.has(r.properties.countryId))
  function actual(changes, chunks = files) {
    const data = changedBorders(chunks, changes)
    const result = new Set()
    for (const f of data.features) for (const line of f.geometry.coordinates) for (let i=1;i<line.length;i++) {
      const a = line[i-1].join(), b = line[i].join()
      const key = a < b ? a+'/'+b : b+'/'+a
      assert.ok(!result.has(key), 'Duplicated sovereign edge ' + key)
      result.add(key)
    }
    return result
  }
  for (const c of countries) {
    const id = c.properties.id
    assert.deepEqual(actual([], new Map([[id, files.get(id)]])), exteriorEdges([c]), id)
  }
  const transfer = sovereign => regionShapes.map(r => ({ regionId: r.properties.id, sovereign: sovereign ?? r.properties.id }))
  assert.deepEqual(actual(transfer('union')), exteriorEdges(regionShapes))
  const separate = new Set()
  for (const r of regionShapes) for (const edge of exteriorEdges([r])) separate.add(edge)
  assert.deepEqual(actual(transfer()), separate)
  console.log('Verified ' + files.size + ' sovereign outlines and ' + separate.size + ' regional edges after union and separation.')

  // Give every atlas subdivision its own title, including enclaves and island
  // groups. Check the centre and both ends of each label against the raw rings.
  const areas = atlas.countries.flatMap(c => c.regions)
  const moves = areas.map(r => ({ regionId: r.id, sovereign: 'state-' + r.id }))
  const shapes = new Map(regionShapes.map(r => [r.properties.id, polygons(r.geometry)]))
  const { labels } = holdings(atlas.countries, moves, changedBorders(files, moves), r => {
    const anchor = anchors[r.id]
    return anchor ? { ...r, longitude: anchor[2], latitude: anchor[3] } : r
  }, moves.map(m => ({ id: m.sovereign })))
  for (const { regionId, sovereign } of moves) {
    const site = labels.get(sovereign)
    assert.ok(site?.width > 0, 'Missing label span in ' + regionId)
    for (const fraction of [-.49, 0, .49]) {
      const x = site.longitude + fraction * site.width * 360 / 512
      assert.ok(shapes.get(regionId).some(([outer, ...holes]) =>
        ringContains(outer, x, site.latitude) && !holes.some(ring => ringContains(ring, x, site.latitude))),
        'Label reached outside ' + regionId)
    }
  }
  console.log('Verified label spans for ' + moves.length + ' newly independent regions.')
}
checkBorders(land[0].features, land[1].features)

// Independently check the projected points against the polygon rings. A
// coarse lake outline can otherwise erase an entire island at tactical zoom.
function checkFrontPositions(regions) {
  const index = new Map(regions.map(feature => [feature.properties.id, feature]))
  const water = lakeIndex(['lakes', 'regional-lakes'].flatMap(name => read('dist/maps/'+name+'.geojson').features))
  const contains = ([outer, ...holes], point) =>
    ringContains(outer, ...point) && !holes.some(ring => ringContains(ring, ...point))
  let count = 0, patches = 0, sectors = 0
  for (const country of atlas.countries) for (const region of country.regions) {
    const anchor = anchors[region.id]
    const at = anchor ? { longitude: anchor[2], latitude: anchor[3] } : region
    const area = frontRegion(index.get(region.id), at.longitude, water)
    const ground = polygons(area.geometry)
    for (const [bearing, widthKm] of [[0, 5], [36.42, 52], [90, 130], [-122.7, 240]]) {
      const axis = frontAxis(at, { bearing, widthKm })
      const lanes = [.2,.7,.5,.98]
      const field = frontSurface(area, axis, { bearing, widthKm, lanes, gaps: [.12,.04,.3,.01],
        control: { nonSovereign: bearing < 0 ? 'A' : 'B' } })
      assert.ok(field, `Missing terrain in ${region.id} at ${bearing}°`)
      for (const [i, depth] of lanes.entries()) {
        const centre = field.at({ along: (i+.5) / lanes.length, depth })
        assert.ok(field.lines[i].length && centre && ground.some(poly => contains(poly, centre)) &&
          !area.water.some(poly => contains(poly, centre)), `Missing sector ${i} in ${region.id} at ${bearing}°`)
        sectors++
      }
      for (const zone of field.zones) for (const [ring] of zone.geometry.coordinates) {
        const [x,y] = ring.slice(0,4).reduce(([a,b],[x,y]) => [a + x/4, b + y/4], [0,0])
        assert.ok(ground.some(poly => contains(poly, [x,y])) && !area.water.some(poly => contains(poly, [x,y])),
          `Control extended beyond land in ${region.id} at ${bearing}° near ${x},${y}`)
        patches++
      }
      for (const [along, depth] of [[.02, .04], [.18, .88], [.5, .5], [.66, .25], [.97, .94]]) {
        const point = field.at({ along, depth }) ?? onLand(area, axis, { along, depth })
        assert.ok(point && ground.some(poly => contains(poly, point)) && !area.water.some(poly => contains(poly, point)),
          `No land position in ${region.id} at ${bearing}° for ${along},${depth}`)
        count++
      }
    }
  }
  console.log(`Checked ${count} deployment positions, ${sectors} sectors and ${patches} control polygons on land in the atlas.`)
}
checkFrontPositions(land[1].features)

const overview = overviewGeometry(land)
function project([lon,lat]) {
  return [lon*512/360, Math.asinh(Math.tan(Math.max(-85.051129, Math.min(85.051129,lat))*Math.PI/180))*256/Math.PI]
}
function checkLevel(layers, z) {
  const kept = new Set()
  for (const [i, layer] of layers.entries()) {
    assert.equal(layer.features.length, land[i].features.length)
    for (const [j, feature] of layer.features.entries()) {
      const source = land[i].features[j]
      assert.deepEqual(feature.properties, source.properties)
      const original = rings(source.geometry)
      const reduced = rings(feature.geometry)
      assert.equal(original.length, reduced.length)
      for (const [n, line] of reduced.entries()) {
        assert.ok(line.length >= 4)
        assert.deepEqual(line[0], line.at(-1))
        for (const point of line) kept.add(point.join(','))
        let from = 0
        for (let k=1; k<line.length; k++) {
          let to = from+1
          while (to < original[n].length && (original[n][to][0] !== line[k][0] || original[n][to][1] !== line[k][1])) to++
          assert.ok(to < original[n].length)
          if (to > from+1) {
            const [a,b] = project(line[k-1]), [c,d] = project(line[k])
            const dx = c-a, dy = d-b
            for(let s=from+1; s<to; s++) {
              const [x,y] = project(original[n][s])
              const t = Math.max(0, Math.min(1, ((x-a)*dx+(y-b)*dy)/(dx*dx+dy*dy || 1)))
              assert.ok(Math.hypot(x-a-t*dx, y-b-t*dy) * 2**z <= 0.250001, 'Excessive error in '+source.properties.id)
            }
          }
          from = to
        }
        assert.equal(from, original[n].length-1)
      }
    }
  }
  // Every use of a shared vertex must make the same keep/drop decision.
  for (const [i, layer] of land.entries()) for (const [j, feature] of layer.features.entries()) {
    const reduced = rings(layers[i].features[j].geometry)
    for (const [n, line] of rings(feature.geometry).entries()) {
      assert.deepEqual(line.filter(point => kept.has(point.join(','))), reduced[n])
    }
  }
  return layers
}
const levels = Array.from({length:4}, (_,z) => checkLevel(overview(z),z))
console.log('Overview rings, shared vertices and subpixel error checked at zooms 0–3.')
const prebuilt = {}
const originalIndexes = {}
const optionsFor = tolerance => ({buffer:2048,extent:8192,maxZoom:18,tolerance,updateable:true})
for (const [i,name] of ['countries','regions','rivers'].entries()) {
  const options = optionsFor(name==='rivers'?8:0)
  const original = land[i] ?? read('public/maps/'+name+'.geojson')
  const key = name === 'countries' ? 'atlas' : name
  originalIndexes[key] = new GeoJSONVT(original, options)
  prebuilt[key] = land[i] ? new GeoJSONVT(original, {...options,buffer:256}) : originalIndexes[key]
  const root='dist/maps/tiles/'+name+'/'
  for(let z=0;z<5;z++) {
    const reference = land[i] && levels[z] ? new GeoJSONVT(levels[z][i],{...options,buffer:256}) : prebuilt[key]
    for(let x=0;x<2**z;x++) for(let y=0;y<2**z;y++) {
      const actual = readFileSync(root+[z,x,y].join('-')+'.pbf')
      assert.ok(encode(reference.getTile(z,x,y)).equals(actual), 'Geometry changed in '+[name,z,x,y].join('/'))
      checked++
    }
  }
}
for (const [name, tolerance] of [['neutral', 0], ['lakes', 8], ['regional-lakes', 6]]) {
  prebuilt[name] = originalIndexes[name] = new GeoJSONVT(read('public/maps/'+name+'.geojson'), optionsFor(tolerance))
}
// A vector tile is a sequence of named protobuf layers. Compare the packed
// bytes against independent encodings of each original layer, including empty tiles.
function comparePacked(z, x, y, actual, sources) {
  const layers = Object.entries(sources).map(([name, index]) => encode(index.getTile(z,x,y), name))
  assert.ok(Buffer.concat(layers).equals(actual), 'Geometry changed in '+[z,x,y].join('/'))
  checked += layers.length
}
for (let x=0;x<32;x++) for (let y=0;y<32;y++) {
  comparePacked(5,x,y,readFileSync('dist/maps/tiles/countries/5-'+x+'-'+y+'.pbf'),prebuilt)
}
for (const [lng,lat] of fixtures) {
  const cache = new Map()
  for (let z=6;z<=13;z++) {
    const col=Math.floor((lng/360+.5)*2**z)
    const row=Math.floor((.5-Math.asinh(Math.tan(Math.PI*lat/180))/(2*Math.PI))*2**z)
    for (const x of [col,(col+1)%2**z]) for (const y of [row,row+1]) {
      const local = { ...originalIndexes }
      for (const name of ['countries','regions','rivers']) {
        const path='dist/maps/tiles/'+name+'/detail-'+(x>>(z-3))+'-'+(y>>(z-3))+'.json'
        if (!cache.has(path)) cache.set(path,new GeoJSONVT(read(path),optionsFor(name==='rivers'?8:0)))
        local[name === 'countries' ? 'atlas' : name] = cache.get(path)
      }
      comparePacked(z,x,y,encodeTile(local,z,x,y),originalIndexes)
    }
  }
}
console.log(checked+' vector tile layers matched the reference geometry at their zoom level.')
