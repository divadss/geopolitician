import { execFileSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'
import { exteriorEdges } from './atlas-topology.mjs'
import { writeOpeningProfile } from './opening-profile.mjs'

const [inputFile, dependencies, mapFolder = 'web/public/maps'] = process.argv.slice(2)
if (!inputFile || !dependencies) throw new Error('Provide RÚIAN municipalities GeoJSON and the directory with polygon-clipping installed.')

const { default: clip } = await import(pathToFileURL(resolve(dependencies, 'node_modules/polygon-clipping/dist/polygon-clipping.cjs.js')))
const root = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const write = (file, value) => writeFileSync(file, JSON.stringify(value) + '\n')
const collection = features => ({ type: 'FeatureCollection', features })
const cadastralFile = join(root, 'data/inputs/czech-cadastres-2015.geojson')
const transfers = [
  {
    catalog: read(join(root, 'data/catalogs/czech-cadastral-transfers.json')),
    geometry: cadastralFile,
    source: 'czechCadastralTransfers',
    name: 'Czech Office for Surveying, Mapping and Cadastre · Archived RÚIAN cadastral outlines',
    url: 'https://services.cuzk.gov.cz/vfr/201512/',
    version: '31 December 2015 snapshot · Act 15/2015 section 7',
    members: 'cadastres',
  },
  {
    catalog: read(join(root, 'data/catalogs/czech-boundary-transfers.json')),
    geometry: inputFile,
    source: 'czechBoundaryTransfers',
    name: 'Czech Office for Surveying, Mapping and Cadastre · RÚIAN municipal outlines',
    url: 'https://ags.cuzk.gov.cz/arcgis/rest/services/RUIAN/MapServer/12',
    version: '2005 transfers reconstructed from current cadastral geometry',
    members: 'municipalities',
  },
]
const profilePath = join(root, 'data/catalogs/world-2000-profile.json')
const profile = read(profilePath)
const regionFile = join(mapFolder, 'regions.geojson')
const all = read(regionFile)
const regions = all.features.filter(feature => feature.properties.countryId === 'CZE')
const byId = new Map(regions.map(feature => [feature.properties.id, feature]))
const border = read(join(mapFolder, 'countries.geojson')).features.find(feature => feature.properties.id === 'CZE')
if (byId.size !== 14 || !border) throw new Error('The atlas must have the Czech national boundary and 14 regions.')

function polygons(feature) {
  const { type, coordinates } = feature.geometry
  if (type === 'Polygon') return [coordinates]
  if (type === 'MultiPolygon') return coordinates
  throw new Error('Expected polygonal geometry.')
}

function area(polygons) {
  return polygons.reduce((sum, polygon) => sum + polygon.reduce((total, ring, ringIndex) => {
    let signed = 0
    for (let i = 1; i < ring.length; i++) {
      const [x0, y0] = ring[i - 1]
      const [x1, y1] = ring[i]
      signed += x0 * y1 - x1 * y0
    }
    return total + Math.abs(signed) / 2 * (ringIndex === 0 ? 1 : -1)
  }, 0), 0)
}

function replaceGeometry(feature, coordinates) {
  if (coordinates.length === 0) throw new Error('Boundary correction removed ' + feature.properties.id)
  feature.geometry = coordinates.length === 1
    ? { type: 'Polygon', coordinates: coordinates[0] } : { type: 'MultiPolygon', coordinates }
}

function requireSameEdges(after, before) {
  if (before.size !== after.size || [...after].some(edge => !before.has(edge))) {
    throw new Error('Czech subdivisions no longer share the exact exterior edges of the national outline.')
  }
}

const epsilon = 1e-8
const national = polygons(border)
const exterior = exteriorEdges([border])
requireSameEdges(exteriorEdges(regions), exterior)
const updated = new Map()
const witnesses = []
let count = 0
for (const transfer of transfers) {
  const { catalog, geometry, source } = transfer
  if (catalog.date <= profile.date) throw new Error('Boundary transfer predates the opening scenario.')
  const bytes = readFileSync(geometry, 'utf8').replaceAll('\r\n', '\n')
  const input = JSON.parse(bytes)
  const entries = new Map(input.features.map(feature => [String(feature.properties.kod), feature]))
  if (entries.size !== input.features.length) throw new Error('Duplicate RÚIAN identifiers in ' + geometry)
  profile.sources[source] = {
    name: transfer.name,
    url: transfer.url,
    version: transfer.version,
    license: 'CC BY 4.0',
    sha256: createHash('sha256').update(bytes).digest('hex'),
  }
  for (const group of catalog.groups) {
    const { openingRegion, receivingRegion } = group
    const opening = byId.get(openingRegion)
    const receiving = byId.get(receivingRegion)
    if (!opening || !receiving || opening === receiving) throw new Error('Invalid regional transfer: ' + openingRegion + '/' + receivingRegion)
    const pair = clip.union(polygons(opening), polygons(receiving))
    const boundaries = Object.entries(group[transfer.members]).map(([id, name]) => {
      const feature = entries.get(id)
      const validJurisdiction = group.archiveMunicipality
        ? feature?.properties.archiveMunicipality === group.archiveMunicipality
        : feature?.properties.nutslau?.startsWith(receivingRegion.replace('-', '0'))
      if (feature?.properties.nazev !== name || !validJurisdiction)
        throw new Error('Wrong or missing RÚIAN unit ' + id + ' (' + name + ')')
      const footprint = polygons(feature)
      const bounded = clip.intersection(footprint, pair)
      if (area(bounded) < area(footprint) * 0.98) throw new Error('Too much of ' + name + ' lies outside the two affected regions.')
      return bounded
    })
    const mask = clip.union(...boundaries)
    const transferred = clip.intersection(polygons(receiving), mask)
    if (area(transferred) > epsilon) {
      replaceGeometry(receiving, clip.difference(polygons(receiving), transferred))
      replaceGeometry(opening, clip.union(polygons(opening), transferred))
    }
    for (const boundary of boundaries) witnesses.push({ openingRegion, boundary })
    count += boundaries.length
    for (const id of [openingRegion, receivingRegion]) {
      if (!updated.has(id)) updated.set(id, new Set())
      updated.get(id).add(source)
    }
  }
}
for (const { openingRegion, boundary } of witnesses) {
  if (area(clip.difference(boundary, polygons(byId.get(openingRegion)))) > epsilon)
    throw new Error('A statutory transfer is outside its opening region ' + openingRegion)
}

const combined = clip.union(...regions.map(polygons))
if (area(clip.xor(national, combined)) > epsilon || regions.reduce((total, feature) => total + area(polygons(feature)), 0) - area(combined) > epsilon)
  throw new Error('The reconstruction introduced an overlap or gap.')
requireSameEdges(exteriorEdges(regions), exterior)

for (const [id, sources] of updated) {
  const identity = profile.territories[id]
  delete identity.boundarySource
  identity.boundaryQuality = 'Reference subdivision with statutory transfer corrections'
  identity.boundarySources = [...sources].sort()
  identity.boundaryHash = createHash('sha256').update(JSON.stringify(byId.get(id).geometry)).digest('hex')
}

const temporary = mkdtempSync(join(tmpdir(), 'opening-czech-boundaries-'))
try {
  const baseLabels = join(temporary, 'base')
  mkdirSync(baseLabels)
  write(join(baseLabels, 'country-labels.geojson'), read(join(mapFolder, 'country-labels.geojson')))
  write(join(baseLabels, 'region-labels.geojson'), collection(read(join(mapFolder, 'region-labels.geojson')).features
    .filter(feature => !updated.has(feature.properties.id))))
  write(regionFile, all)
  execFileSync(process.execPath, [join(root, 'scripts/prepare-labels.mjs'), mapFolder, baseLabels], { stdio: 'inherit' })
  writeOpeningProfile(profilePath, profile)
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
console.log('Reconstructed ' + updated.size + ' opening regions from ' + count + ' statutory transfers.')
