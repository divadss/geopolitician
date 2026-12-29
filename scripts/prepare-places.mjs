import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { createHash } from 'node:crypto'

// Fingerprints of the qualifying source records (id:population, two years
// for WUP). Merging alternate names must preserve every original record.
const catalogues = {
  geonames: '2a2528544d8984c4c2eddb0e314f2091d381e116f00fae4236cd2cf8ed534012',
  wup: '3a3e20872e7316a78a5cfa8091fa781e51f86317a08145292bd2ac6716ac38e6',
  simplemaps: '17e2fef2a93f7520d4a667992c70a7d703fc73fc7c74429172c015cd7eabf7ae',
}
const fields = ['region', 'name', 'longitude', 'latitude', 'zoom', 'rank', 'aliases', ...Object.keys(catalogues)]

export function settlementFeatures(regions) {
  const territories = new Map(regions.map(({ properties: p }) => [p.id, p.name]))
  const records = Object.keys(catalogues).map(() => new Map())
  const rows = readFileSync(new URL('../data/inputs/settlements.tsv', import.meta.url), 'utf8').trimEnd().split(/\r?\n/)
  if (rows.shift() !== fields.join('\t')) throw new Error('Unexpected settlement fields')
  const features = rows.map(row => {
    const [id, name, x, y, z, order, aliases, ...sources] = row.split('\t')
    const territory = territories.get(id)
    const zoom = Number(z), rank = Number(order), coordinates = [Number(x), Number(y)]
    if (!territory || !name || !x || !y || !order || !aliases || sources.length !== records.length ||
        !coordinates.every(Number.isFinite) || !(zoom >= 2 && zoom <= 8) || !Number.isInteger(rank) || rank < 0)
      throw new Error('Invalid settlement ' + row)
    for (const [i, source] of sources.entries()) {
      if (source === '-') continue
      for (const record of source.split('|')) {
        const [key, ...population] = record.split(':').map(Number)
        if (!Number.isInteger(key) || key <= 0 || records[i].has(key) ||
            population.length !== (i === 1 ? 2 : 1) || population.some(n => !Number.isInteger(n) || n < 0))
          throw new Error('Invalid or duplicate source record ' + record + ' for ' + name)
        records[i].set(key, record)
      }
    }
    const properties = { id, territory, name, zoom, rank }
    if (aliases !== '-') properties.aliases = aliases.split('|')
    return { type: 'Feature', properties, geometry: { type: 'Point', coordinates } }
  })
  for (const [i, [source, expected]] of Object.entries(catalogues).entries()) {
    const required = [...records[i].values()].filter(row => row.split(':').slice(1).some(n => Number(n) > 500_000))
    const hash = createHash('sha256').update(required.sort().join('\n')).digest('hex')
    if (hash !== expected) throw new Error('Changed coverage above 500,000 for ' + source + '. Check the source snapshot.')
  }
  const missing = new Set(territories.keys())
  for (const { properties } of features) missing.delete(properties.id)
  if (missing.size) throw new Error('No settlement in ' + [...missing].join(', '))
  return features
}

export function preparePlaces(atlas) {
  const regions = JSON.parse(readFileSync(join(atlas, 'regions.geojson'), 'utf8')).features
  const features = settlementFeatures(regions)
  const rows = features.map(feature => JSON.stringify(feature)).join(',\n')
  writeFileSync(join(atlas, 'places.geojson'), '{"type":"FeatureCollection","features":[\n' + rows + '\n]}\n')
  return features.length
}

if (import.meta.main) console.log('Prepared %d settlements.', preparePlaces(process.argv[2] ?? 'web/public/maps'))
