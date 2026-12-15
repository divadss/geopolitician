import { readFileSync, writeFileSync } from 'node:fs'
import { portAnchors } from '../web/port-anchors.mjs'

// Natural Earth 1:10m v5.1.2, see docs/DATA.md for the four GeoJSON inputs.
const files = process.argv.slice(2)
if (files.length !== 4) throw Error('Expected global, European, North American and Australian rivers.')
const source = files.flatMap(file => JSON.parse(readFileSync(file, 'utf8')).features)
  .filter(f => f.geometry && !/Canal/.test(f.properties.featurecla))
const used = new Set()
portAnchors(source, used)
const features = [...used].map(i => {
  const { geometry, properties } = source[i]
  return { type: 'Feature', properties: { name: properties.name }, geometry }
})
writeFileSync(new URL('../web/public/maps/port-rivers.geojson', import.meta.url),
  JSON.stringify({ type: 'FeatureCollection', features }, (_, v) => typeof v === 'number' ? +v.toFixed(5) : v) + '\n')
