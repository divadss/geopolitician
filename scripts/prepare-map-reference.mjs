import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, rmdirSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join, resolve } from 'node:path'

const [inputs, mapshaper, atlas = 'web/public/maps'] = process.argv.slice(2)
if (!inputs || !mapshaper) throw new Error('Provide the extracted Natural Earth inputs and the Mapshaper CLI.')

const read = file => JSON.parse(readFileSync(file, 'utf8')).features
const write = (file, features) => writeFileSync(join(atlas, file + '.geojson'),
  JSON.stringify({ type: 'FeatureCollection', features }) + '\n')
const temporary = mkdtempSync(join(tmpdir(), 'worldsim-map-reference-'))
const outputs = []
function convert(file, ...operations) {
  const output = join(temporary, outputs.length + '.geojson')
  outputs.push(output)
  execFileSync(process.execPath, [resolve(mapshaper), join(inputs, file), ...operations,
    '-o', 'format=geojson', 'precision=0.0001', output], { stdio: 'inherit' })
  return read(output)
}

const coordinates = point => point.map(value => Number(value.toFixed(4)))
const label = (name, kind, zoom, rank, point) => ({
  type: 'Feature', properties: { name, kind, zoom, rank },
  geometry: { type: 'Point', coordinates: coordinates(point) },
})
const landscapeTypes = new Map([
  ['Range/mtn', 'mountains'], ['Foothills', 'mountains'], ['Plateau', 'plateau'], ['Desert', 'desert'],
  ['Plain', 'plain'], ['Lowland', 'plain'], ['Basin', 'plain'], ['Depression', 'plain'],
  ['Valley', 'valley'], ['Gorge', 'valley'], ['Delta', 'wetland'], ['Wetlands', 'wetland'],
  ['Tundra', 'tundra'], ['Island', 'island'], ['Island group', 'island'], ['Peninsula', 'coast'], ['Pen/cape', 'coast'],
])
const riversInSeed = new Set(['Nile', 'Amazon', 'Danube', 'Mississippi', 'Mekong', 'Elbe · Labe', 'Vltava'])
const lakesInSeed = new Set(['Great Lakes', 'Caspian Sea', 'Lake Victoria', 'Lake Baikal'])
const lakeFilter = '(featurecla !== "Reservoir" || !(year > 1999))'

try {
  const landscape = read('data/inputs/landscape-labels.geojson')
  for (const { properties } of landscape) {
    if (riversInSeed.has(properties.name)) properties.kind = 'river'
    if (lakesInSeed.has(properties.name)) properties.kind = 'lake'
  }
  const usedNames = new Set([...landscape.map(({ properties }) => properties.name.toLowerCase()), 'elbe'])
  const naturalNames = [
    ...convert('landscapes/ne_10m_geography_regions_polys.shp', '-points', 'inner').flatMap(({ properties: p, geometry }) => {
      const kind = landscapeTypes.get(p.FEATURECLA)
      const name = p.NAME_EN || p.LABEL || p.NAME
      return name && kind && geometry ? [label(name, kind, p.MIN_LABEL, p.SCALERANK + 12, geometry.coordinates)] : []
    }),
    ...convert('regions/ne_10m_geography_regions_points.shp').flatMap(({ properties: p, geometry }) => {
      const kind = p.featurecla === 'cape' ? 'coast' : p.featurecla.startsWith('island') ? 'island' : null
      const name = p.name_en || p.label || p.name
      return name && kind && geometry ? [label(name, kind, p.min_zoom, p.scalerank + 20, geometry.coordinates)] : []
    }),
  ].sort((a, b) => a.properties.rank - b.properties.rank || a.properties.zoom - b.properties.zoom)
  for (const feature of naturalNames) {
    const key = feature.properties.name.toLowerCase()
    if (usedNames.has(key)) continue
    usedNames.add(key)
    landscape.push(feature)
  }
  for (const { properties: { name, rank }, geometry } of read(join(atlas, 'rivers.geojson'))) {
    const key = name.toLowerCase()
    if (usedNames.has(key)) continue
    const lines = geometry.type === 'LineString' ? [geometry.coordinates] : geometry.coordinates
    const largest = lines.reduce((best, line) => line.length > best.length ? line : best)
    usedNames.add(key)
    landscape.push(label(name, 'river', rank <= 25 ? 2 : rank <= 90 ? 4 : rank <= 190 ? 5 : rank <= 320 ? 6 : 7,
      24 + rank, largest[Math.floor(largest.length / 2)]))
  }
  const lakesSource = 'lakes/ne_10m_lakes.shp'
  const lakeNames = convert(lakesSource, '-filter', lakeFilter + ' && min_zoom <= 6 && !!name', '-points', 'inner')
  for (const { properties: p, geometry } of lakeNames) {
    if (!geometry || usedNames.has(p.name.toLowerCase())) continue
    landscape.push(label(p.name, 'lake', p.min_label, 26 + p.scalerank, geometry.coordinates))
  }
  const regionalLakes = convert(lakesSource, '-filter', lakeFilter + ' && min_zoom >= 4',
    '-simplify', '18%', 'keep-shapes', '-clean', 'overlap-rule=min-area', '-filter-fields', 'min_zoom')
    .map(({ geometry, properties }) => ({
      type: 'Feature', properties: { zoom: properties.min_zoom }, geometry,
    }))
  const places = convert('cities/ne_50m_populated_places_simple.shp',
    '-filter', 'featurecla !== "Scientific station" && !!name',
    '-join', resolve(atlas, 'regions.geojson'), 'fields=id,name', 'prefix=territory_')
    .flatMap(({ geometry, properties: p }) => p.territory_id ? [{
      type: 'Feature', geometry,
      properties: { id: p.territory_id, territory: p.territory_name, name: p.name, zoom: Math.max(2, p.min_zoom), rank: p.scalerank },
    }] : [])
  if (landscape.length < 1000 || regionalLakes.length < 500 || places.length < 1000) throw new Error('Incomplete Natural Earth coverage.')
  write('landscape-labels', landscape)
  write('regional-lakes', regionalLakes)
  write('places', places)
  console.log(`Prepared ${landscape.length} geographic labels, ${regionalLakes.length} lakes and ${places.length} settlements.`)
} finally {
  for (const file of outputs) rmSync(file, { force: true })
  rmdirSync(temporary)
}
