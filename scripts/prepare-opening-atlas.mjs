import { execFileSync } from 'node:child_process'
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { exteriorEdges } from './atlas-topology.mjs'
import { federalOwners, openingTerritories, regionNames } from './world-2000-policy.mjs'

const [mapshaper, folder = 'web/public/maps'] = process.argv.slice(2)
if (!mapshaper) throw new Error('Provide the Mapshaper CLI.')

const project = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const collection = features => ({ type: 'FeatureCollection', features })
const write = (file, value) => writeFileSync(file, JSON.stringify(value) + '\n')
const countriesFile = join(folder, 'countries.geojson')
const regionsFile = join(folder, 'regions.geojson')
const atlasFile = join(folder, 'atlas.json')
const countries = read(countriesFile).features
const regions = read(regionsFile).features
const atlas = read(atlasFile)
const temporary = mkdtempSync(join(tmpdir(), 'opening-atlas-'))
const historicalNames = new Map(Object.entries(openingTerritories).filter(([, territory]) => territory.name)
  .map(([id, territory]) => [id, territory.name]))
const changedCountries = new Set([...Object.values(federalOwners), ...historicalNames.keys()])

try {
  const byCountry = new Map(countries.map(country => [country.properties.id, country]))
  const directory = new Map(atlas.countries.map(country => [country.id, country]))
  const cachedLabels = read(join(folder, 'country-labels.geojson')).features
    .filter(feature => byCountry.has(feature.properties.id) && !changedCountries.has(feature.properties.id))
  write(join(temporary, 'country-labels.geojson'), collection(cachedLabels))
  const profile = read(join(project, 'data/catalogs/world-2000-profile.json'))
  for (const [regionId, owner] of Object.entries(federalOwners)) {
    const region = byCountry.get(regionId)
    if (!region) continue
    const country = byCountry.get(owner)
    const before = exteriorEdges([country, region])
    const parts = join(temporary, owner + '-parts.geojson')
    const output = join(temporary, owner + '.geojson')
    write(parts, collection([country, { ...region, properties: country.properties }]))
    execFileSync(process.execPath, [resolve(mapshaper), parts, '-dissolve', 'id', '-o', 'format=geojson', output], { stdio: 'inherit' })
    const [merged] = read(output).features
    const after = exteriorEdges([merged])
    if (before.size !== after.size || [...after].some(edge => !before.has(edge))) throw new Error('Changed exterior boundary of ' + owner)
    country.geometry = merged.geometry
    byCountry.delete(regionId)

    const national = directory.get(owner)
    const member = directory.get(regionId)
    national.gdpPerCapita = Math.round((national.gdpPerCapita * national.population +
      member.gdpPerCapita * member.population) / (national.population + member.population))
    national.population += member.population
    national.areaKm2 += member.areaKm2
    national.regions.push(...member.regions)
    directory.delete(regionId)
  }

  for (const [id, name] of historicalNames) {
    byCountry.get(id).properties.name = name
    directory.get(id).name = name
  }
  for (const region of regions) {
    const { id, countryId } = region.properties
    region.properties.countryId = federalOwners[countryId] ?? countryId
    region.properties.name = regionNames[id] ?? region.properties.name
  }
  for (const country of directory.values()) {
    const identity = profile.territories[country.id]
    country.flag = identity.flag ?? null
    country.flagStatus = identity.flagStatus
    for (const region of country.regions) {
      if (regionNames[region.id] && region.name !== regionNames[region.id]) {
        region.aliases = [region.name]
        region.name = regionNames[region.id]
      }
      const identity = profile.territories[region.id]
      if (identity?.flag) region.flag = identity.flag
      if (identity?.flagSprite) region.flagSprite = identity.flagSprite
    }
    country.regions.sort((a, b) => a.name.localeCompare(b.name, 'en'))
  }

  atlas.countries = [...directory.values()].sort((a, b) => a.name.localeCompare(b.name, 'en'))
  write(countriesFile, collection([...byCountry.values()]))
  write(regionsFile, collection(regions))
  write(atlasFile, atlas)
  execFileSync(process.execPath, [join(project, 'scripts/prepare-labels.mjs'), folder, temporary], { stdio: 'inherit' })
} finally {
  rmSync(temporary, { recursive: true, force: true })
}
