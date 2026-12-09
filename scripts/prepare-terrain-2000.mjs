import { createHash } from 'node:crypto'
import { closeSync, openSync, readFileSync, readSync, statSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { createTransportAccess } from './transport-access.mjs'

const [input, atlas = 'web/public/maps', output = 'data/catalogs/terrain-2000.json', rawCover, localCover] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory containing relief.grd and h5wasm.')
if (!!rawCover !== !!localCover) throw new Error('Provide the GLC2000 BIL and a destination for its local regional summaries.')

const { default: h5 } = await import(pathToFileURL(resolve(input, 'node_modules/h5wasm/dist/node/hdf5_hl.js')))
await h5.ready
const file = new h5.File(resolve(input, 'relief.grd'), 'r')
const longitude = file.get('lon').value
const latitude = file.get('lat').value
const heights = file.get('z')
const scale = heights.attrs.scale_factor.value[0]
const elevation = heights.value
const width = longitude.length
const height = latitude.length
file.close()

const read = file => JSON.parse(readFileSync(file, 'utf8'))
const features = read(resolve(atlas, 'regions.geojson')).features
const world = read('data/scenarios/00-world.json')
const access = createTransportAccess(read('data/catalogs/transport-2000.json').sites)
const radians = Math.PI / 180
const latitudeWeight = latitude.map(y => Math.cos(y * radians))
const stepX = longitude[1] - longitude[0]
const stepY = latitude[1] - latitude[0]
if (stepX <= 0 || stepY <= 0 || elevation.length !== width * height) throw new Error('Invalid relief grid.')
const landCover = rawCover ? sampleCover(rawCover) : null
const covers = {}
const classes = ['Forest', 'Cropland', 'Other vegetation', 'Bare ground', 'Water', 'Snow and ice', 'Built-up land']

function sampleCover(file) {
  const columns = 40320
  const rows = 16353
  const resolution = 1 / 112
  if (statSync(file).size !== columns * rows) throw new Error('Expected the GLC2000 v1.1 global BIL file.')
  const samples = new Uint8Array(width * height)
  const buffer = Buffer.alloc(columns)
  const source = openSync(file, 'r')
  try {
    for (let y = 0; y < height; y++) {
      const row = Math.floor((90 - latitude[y]) / resolution)
      if (row >= rows) continue
      if (readSync(source, buffer, 0, columns, row * columns) !== columns) throw new Error('Truncated land-cover row.')
      for (let x = 0; x < width; x++) {
        const code = buffer[Math.floor((180 + longitude[x]) / resolution)]
        const index = code >= 1 && code <= 10 ? 1 : code >= 11 && code <= 15 ? 3 :
          code >= 16 && code <= 18 ? 2 : code >= 19 && code <= 22 ? code - 15 : 0
        samples[y * width + x] = index
      }
    }
  } finally {
    closeSync(source)
  }
  return samples
}

function sampleProfile(feature, region) {
  let weight = 0
  let mean = 0
  let highland = 0
  let rugged = 0
  let samples = 0
  const coverWeights = landCover ? Array(classes.length + 1).fill(0) : null

  function add(row, column) {
    const index = row * width + column
    const metres = elevation[index] * scale
    const neighbours = [
      elevation[row * width + (column + width - 1) % width] * scale,
      elevation[row * width + (column + 1) % width] * scale,
      elevation[Math.max(0, row - 1) * width + column] * scale,
      elevation[Math.min(height - 1, row + 1) * width + column] * scale,
    ].filter(value => value >= -450)
    const contribution = latitudeWeight[row]
    samples++
    weight += contribution
    mean += metres * contribution
    if (metres >= 1000) highland += contribution
    if (neighbours.some(value => Math.abs(metres - value) >= 300)) rugged += contribution
    if (coverWeights) coverWeights[landCover[index]] += contribution
  }

  const polygons = feature?.geometry.type === 'Polygon' ? [feature.geometry.coordinates] : feature?.geometry.coordinates ?? []
  for (const polygon of polygons) {
    const ys = polygon.map(ring => ring.reduce(([low, high], [, y]) => [Math.min(low, y), Math.max(high, y)], [90, -90]))
    const first = Math.max(0, Math.ceil((ys[0][0] - latitude[0]) / stepY))
    const last = Math.min(height - 1, Math.floor((ys[0][1] - latitude[0]) / stepY))
    for (let row = first; row <= last; row++) {
      const y = latitude[row]
      const crossings = []
      for (const [index, ring] of polygon.entries()) {
        const [low, high] = ys[index]
        if (y < low || y >= high) continue
        for (let i = 1; i < ring.length; i++) {
          const [x0, y0] = ring[i - 1]
          const [x1, y1] = ring[i]
          if ((y0 > y) !== (y1 > y)) crossings.push(x0 + (y - y0) * (x1 - x0) / (y1 - y0))
        }
      }
      crossings.sort((a, b) => a - b)
      for (let index = 0; index + 1 < crossings.length; index += 2) {
        const start = Math.max(0, Math.ceil((crossings[index] - longitude[0]) / stepX))
        const stop = Math.min(width - 1, Math.floor((crossings[index + 1] - longitude[0]) / stepX))
        for (let column = start; column <= stop; column++) {
          if (elevation[row * width + column] * scale >= -450) add(row, column)
        }
      }
    }
  }

  const transportAccess = access(region.longitude, region.latitude)
  if (coverWeights) {
    const classified = weight - coverWeights[0]
    if (classified > 0) covers[region.id] = Object.fromEntries(classes.flatMap((name, index) => {
      const share = Math.round(1000 * coverWeights[index + 1] / classified) / 1000
      return share > 0 ? [[name, share]] : []
    }))
  }
  if (!samples) {
    const row = Math.max(0, Math.min(height - 1, Math.round((region.latitude - latitude[0]) / stepY)))
    const column = (Math.round((region.longitude - longitude[0]) / stepX) + width) % width
    const nearest = Math.max(0, elevation[row * width + column] * scale)
    return { samples: 1, meanElevation: Math.round(nearest), highlandShare: nearest >= 1000 ? 1 : 0,
      ruggedShare: 0, transportAccess, quality: 'Station approximation' }
  }
  return { samples, meanElevation: Math.round(mean / weight), highlandShare: Math.round(1000 * highland / weight) / 1000,
    ruggedShare: Math.round(1000 * rugged / weight) / 1000, transportAccess, quality: 'Area-weighted reconstruction' }
}

const geometry = new Map(features.map(feature => [feature.properties.id, feature]))
const profiles = Object.fromEntries(world.countries.flatMap(country => country.regions.map(region =>
  [region.id, sampleProfile(geometry.get(region.id), region)])))
const sha256 = createHash('sha256').update(readFileSync(resolve(input, 'relief.grd'))).digest('hex')
writeFileSync(output, JSON.stringify({ sha256, profiles }) + '\n')
if (localCover) writeFileSync(localCover, JSON.stringify({ profiles: covers }) + '\n')
console.log('Prepared terrain for ' + Object.keys(profiles).length + ' regions.')
