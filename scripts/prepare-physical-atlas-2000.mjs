import { createHash } from 'node:crypto'
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, resolve } from 'node:path'
import { createRequire } from 'node:module'
import { pathToFileURL } from 'node:url'
import { grid, regionalShares } from './physical-grid.mjs'
import { applyIslandClimate } from './island-climate-2000.mjs'
import { physicalLayers } from '../web/src/physical-layers.ts'

const [input, atlas = 'web/public/maps', output = 'data/catalogs/physical-atlas-2000.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the historical GeoTIFF inputs, geotiff and pngjs.')
const dependencies = createRequire(resolve(input, 'package.json'))
const { fromFile } = await import(pathToFileURL(resolve(input, 'node_modules/geotiff/dist-module/geotiff.js')))
const { PNG } = dependencies('pngjs')
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const digest = value => createHash('sha256').update(value).digest('hex')

async function loadRaster(name) {
  const path = resolve(input, name)
  const source = await fromFile(path)
  try {
    const image = await source.getImage()
    return { raster: grid(image), bands: await image.readRasters(), hash: digest(readFileSync(path)) }
  } finally {
    await source.close()
  }
}

const climateLayers = Object.keys(physicalLayers.climate.colors)
const classGroups = { A: 0, B: 1, C: 2, D: 3, E: 4 }
const classes = new Map([...readFileSync(resolve(input, 'legend.txt'), 'utf8').matchAll(/^\s*(\d+):\s+([ABCDE])/gm)]
  .map(match => [Number(match[1]), classGroups[match[2]]]))
if (classes.size !== 30) throw new Error('Unexpected Köppen–Geiger classification.')
const climate = await loadRaster('koppen_geiger_0p1.tif')
function* climateFractions(index) {
  const category = classes.get(climate.bands[0][index])
  if (category !== undefined) yield [category, 1]
}

const cover = await loadRaster('land-cover-1999.tif')
const coverLayers = Object.keys(physicalLayers['land-cover'].colors)
// The year archive orders class IDs lexically. Compare against the class archive at the same date.
const coverBands = [0, 10, 100, 11, 110, 12, 120, 121, 122, 130, 140, 150, 151, 152, 153, 160, 170, 180,
  190, 20, 200, 201, 202, 210, 220, 30, 40, 50, 60, 61, 62, 70, 71, 72, 80, 81, 82, 90]
if (coverBands.length !== cover.bands.length)
  throw new Error('Unexpected ESA CCI land-cover band order.')

const coverClasses = {
  Forest: [50, 60, 61, 62, 70, 71, 72, 80, 81, 82, 90, 100],
  Cropland: [10, 11, 12, 20, 30, 40],
  'Shrubland and grassland': [110, 120, 121, 122, 130, 140, 150, 151, 152, 153],
  'Wetland vegetation': [160, 170, 180],
  'Bare ground': [200, 201, 202],
  Water: [210],
  'Snow and ice': [220],
  'Built-up land': [190],
}
const groups = coverLayers.map(label => coverClasses[label].map(code => {
  const band = coverBands.indexOf(code)
  if (band < 0) throw new Error('Missing cover class ' + code)
  return cover.bands[band]
}))
const fractions = groups.map(group => {
  const total = new Float32Array(cover.raster.width * cover.raster.height)
  for (const band of group)
    for (let index = 0; index < total.length; index++)
      if (band[index] > 0) total[index] += band[index]
  return total
})
const water = coverLayers.indexOf('Water')
function* coverFractions(index) {
  if (fractions[water][index] > 0.995) return
  for (const [category, values] of fractions.entries())
    if (values[index] > 0) yield [category, values[index]]
}

const geometries = new Map(read(resolve(atlas, 'regions.geojson')).features
  .map(feature => [feature.properties.id, feature.geometry]))
const world = read('data/scenarios/00-world.json')
const regions = {}
for (const country of world.countries) {
  for (const region of country.regions) {
    const shape = geometries.get(region.id)
    if (!shape) throw new Error('Missing physical atlas geometry for ' + region.id)
    regions[region.id] = {
      climate: regionalShares(shape, climate.raster, region, climateLayers, climateFractions),
      landCover: regionalShares(shape, cover.raster, region, coverLayers, coverFractions),
    }
  }
}

const tiles = {}
function createTiles(id, raster, shares) {
  const colors = Object.values(physicalLayers[id].colors).map(hex =>
    [1, 3, 5].map(offset => Number.parseInt(hex.slice(offset, offset + 2), 16)))
  const size = 256
  for (let z = 0; z <= 3; z++) {
    const count = 2 ** z
    const pixels = count * size
    const latitudes = Array.from({ length: pixels }, (_, y) =>
      Math.atan(Math.sinh(Math.PI * (1 - 2 * (y + 0.5) / pixels))) * 180 / Math.PI)
    const longitudes = Array.from({ length: pixels }, (_, x) => (x + 0.5) * 360 / pixels - 180)
    for (let x = 0; x < count; x++) {
      for (let y = 0; y < count; y++) {
        const image = new PNG({ width: size, height: size })
        for (let row = 0; row < size; row++) {
          for (let column = 0; column < size; column++) {
            const index = raster.index(longitudes[x * size + column], latitudes[y * size + row])
            const offset = (row * size + column) * 4
            let red = 0, green = 0, blue = 0, total = 0
            for (const [category, share] of shares(index)) {
              const [r, g, b] = colors[category]
              red += r * share
              green += g * share
              blue += b * share
              total += share
            }
            if (total === 0) continue
            image.data[offset] = Math.round(red / total)
            image.data[offset + 1] = Math.round(green / total)
            image.data[offset + 2] = Math.round(blue / total)
            image.data[offset + 3] = 255
          }
        }
        const name = `physical/${id}/${z}/${x}/${y}.png`
        const path = resolve(atlas, name)
        const bytes = PNG.sync.write(image)
        mkdirSync(dirname(path), { recursive: true })
        writeFileSync(path, bytes)
        tiles[name] = digest(bytes)
      }
    }
  }
}
createTiles('climate', climate.raster, climateFractions)
createTiles('land-cover', cover.raster, coverFractions)

const sources = {
  climate: {
    name: 'Beck et al. · Köppen–Geiger maps',
    url: 'https://www.gloh2o.org/koppen/',
    version: 'V3 · 1961–1990 · 0.1 degrees',
    license: 'CC BY 4.0',
    sha256: climate.hash,
  },
  landCover: {
    name: 'Aidin Niamir · Fraction of global land cover classes · ESA CCI derived variables',
    url: 'https://doi.org/10.5281/zenodo.11407287',
    version: '1999 A050, regrouped land-cover fractions',
    license: 'CC BY 4.0',
    sha256: cover.hash,
  },
}
applyIslandClimate(regions)
writeFileSync(output, JSON.stringify({ opening: '2000-01-01', sources, regions, tiles }) + '\n')
console.log(`Prepared ${Object.keys(tiles).length} physical tiles and ${Object.keys(regions).length} regional records.`)
