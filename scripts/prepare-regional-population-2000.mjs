import { createHash } from 'node:crypto'
import { createReadStream, readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { grid, rowSpans } from './physical-grid.mjs'

const [inputFile, dependencies, output = 'data/catalogs/regional-population-2000.json'] = process.argv.slice(2)
if (!inputFile || !dependencies) throw new Error('Provide the 2000 GHS-POP 30 arc-second mosaic and a local geotiff installation.')

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const { fromFile } = await import(pathToFileURL(resolve(dependencies, 'node_modules/geotiff/dist-module/geotiff.js')))
const features = read('web/public/maps/regions.geojson').features
const world = read('data/scenarios/00-world.json')
const history = read('data/catalogs/world-2000-profile.json')
const regions = world.countries.flatMap(country => country.regions.map(region => ({
  ...region,
  government: history.territories[country.id].status === 'Constituent territory' ? history.territories[country.id].sovereign : country.id,
})))
const index = new Map(regions.map((region, i) => [region.id, i]))
if (features.length !== regions.length || features.some(feature => !index.has(feature.properties.id)))
  throw new Error('The atlas and opening regions differ.')

const source = await fromFile(inputFile)
const population = new Float64Array(regions.length)
const samples = new Uint32Array(regions.length)
try {
  const image = await source.getImage()
  const raster = grid(image)
  const [west, south, east, north] = image.getBoundingBox()
  if (west > -179 || east < 179 || south >= -54 || north <= 75 || Math.abs(raster.width - 43200) > 2 ||
    image.getSamplesPerPixel() !== 1)
    throw new Error('Expected the global GHS-POP 30 arc-second mosaic in longitude and latitude.')
  const fragments = Array.from({ length: raster.height }, () => [])
  for (const feature of features) {
    const region = index.get(feature.properties.id)
    for (const span of rowSpans(feature.geometry, raster))
      fragments[span.row].push({ start: span.start, stop: span.stop, region })
  }

  const stripHeight = image.getTileHeight()
  for (let first = 0; first < raster.height; first += stripHeight) {
    const last = Math.min(raster.height, first + stripHeight)
    let left = raster.width
    let right = 0
    for (let row = first; row < last; row++) {
      for (const span of fragments[row]) {
        left = Math.min(left, span.start)
        right = Math.max(right, span.stop + 1)
      }
    }
    if (left === raster.width) continue
    const [values] = await image.readRasters({ window: [left, first, right, last] })
    for (let row = first; row < last; row++) {
      const offset = (row - first) * (right - left) - left
      for (const { start, stop, region } of fragments[row]) {
        let residents = 0
        let count = 0
        for (let cell = start; cell <= stop; cell++) {
          const value = values[offset + cell]
          if (Number.isFinite(value) && value >= 0) {
            residents += value
            count++
          }
        }
        population[region] += residents
        samples[region] += count
      }
    }
  }
} finally {
  await source.close()
}

const sha256 = createHash('sha256')
for await (const chunk of createReadStream(inputFile)) sha256.update(chunk)
const sourceInfo = {
  name: 'European Commission Joint Research Centre · GHS-POP',
  url: 'https://doi.org/10.2905/2ff68a52-5b5b-4a22-8f40-c41da8332cfe',
  version: 'GHS_POP_E2000_GLOBE_R2023A_4326_30ss_V1_0',
  license: 'CC BY 4.0',
  sha256: sha256.digest('hex'),
}
const comparison = Object.fromEntries(regions.map((region, i) => [region.id, {
  government: region.government,
  gridPopulation: samples[i] ? Math.round(population[i]) : null,
  samples: samples[i],
}]))
const total = population.reduce((sum, value) => sum + value, 0)
if (!Number.isFinite(total) || total < 5_000_000_000 || total > 7_000_000_000)
  throw new Error('Regional population estimates do not sum to a plausible global population for 2000.')
writeFileSync(output, JSON.stringify({
  opening: world.start,
  rasterPopulation: Math.round(total),
  source: sourceInfo,
  methodology: 'Sum of estimated resident population for cell centers inside each opening-atlas region. Grid values are independent of simulated national totals.',
  regions: comparison,
}) + '\n')
console.log(`Sampled ${regions.filter((_, i) => samples[i]).length} of ${regions.length} regions.`)
