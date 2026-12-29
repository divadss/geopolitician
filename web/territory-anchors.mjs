import { readFileSync } from 'node:fs'
import { ringContains } from '../scripts/atlas-topology.mjs'

const read = name => JSON.parse(readFileSync(new URL('./public/maps/' + name, import.meta.url), 'utf8'))
const features = name => new Map(read(name + '.geojson').features.map(f => [f.properties.id, f.geometry]))

function contains({ type, coordinates }, x, y) {
  const polygons = type === 'Polygon' ? [coordinates] : coordinates
  return polygons.some(([outer, ...holes]) => ringContains(outer, x, y) &&
    !holes.some(ring => ringContains(ring, x, y)))
}

// Use the label's verified interior point for an island group or concave
// territory whose simulation centroid is outside. Keep this language independent.
export function territoryAnchors(regions = read('regions.geojson')) {
  const { countries } = read('atlas.json')
  const anchors = {}
  for (const [entries, source, labels] of [
    [countries, read('countries.geojson'), 'country-labels'],
    [countries.flatMap(c => c.regions), regions, 'region-labels'],
  ]) {
    const areas = new Map(source.features.map(f => [f.properties.id, f.geometry]))
    const points = features(labels)
    for (const { id, longitude, latitude } of entries) {
      const area = areas.get(id)
      if (contains(area, longitude, latitude)) continue
      const [x, y] = points.get(id).coordinates
      if (!contains(area, x, y)) throw Error('Missing interior point for ' + id)
      anchors[id] = [longitude, latitude, x, y]
    }
  }
  return anchors
}
