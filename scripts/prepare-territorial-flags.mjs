import { createHash } from 'node:crypto'
import { existsSync, readFileSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { applyTerritorialFlags, readFlagSymbols, sanitizeFlag } from './opening-flag-assets.mjs'
import { writeOpeningProfile } from './opening-profile.mjs'

const [input, dependencies = input] = process.argv.slice(2)
if (!input) throw new Error('Provide verified opening flag SVG files and the directory with SVGO installed.')

const { optimize } = await import(pathToFileURL(resolve(dependencies, 'node_modules/svgo/lib/svgo-node.js')))
const manifestPath = 'data/catalogs/territorial-flags-2000.json'
const spritePath = 'web/public/flags/territorial.svg'
const profilePath = 'data/catalogs/world-2000-profile.json'
const atlasPath = 'web/public/maps/atlas.json'
const read = file => JSON.parse(readFileSync(file, 'utf8'))
const manifest = read(manifestPath)
const profile = read(profilePath)
const existing = existsSync(spritePath) ? readFlagSymbols(readFileSync(spritePath, 'utf8')) : new Map()
const metadata = Object.values(read(join(input, 'commons.json')).query.pages)
const sprite = []
for (const [region, flag] of Object.entries(manifest.flags)) {
  const notices = metadata.find(page => page.title === 'File:' + flag.file)?.imageinfo?.[0]?.extmetadata
  if (!notices || notices.LicenseShortName?.value !== (flag.artworkLicense ?? manifest.artworkLicense) ||
      notices.AttributionRequired?.value !== 'false')
    throw new Error('Opening flag artwork needs a license review for ' + region)
  const id = region.toLowerCase()
  const filename = join(input, id + '.svg')
  if (!existsSync(filename) && existing.has(id)) {
    const symbol = existing.get(id)
    if (profile.territories[region]?.flagHash !== createHash('sha256').update(symbol).digest('hex'))
      throw new Error('Existing flag hash differs from the opening profile for ' + region)
    sprite.push(symbol)
    continue
  }
  const optimizeResult = optimize(readFileSync(filename, 'utf8'), {
    path: filename, multipass: true,
    plugins: [{ name: 'inlineStyles', params: { onlyMatchedOnce: false } }, 'convertStyleToAttrs', 'preset-default'],
  })
  sprite.push(sanitizeFlag(optimizeResult.data, id))
}
writeFileSync(spritePath, '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink">\n' +
  sprite.join('\n') + '\n</svg>\n')

applyTerritorialFlags(profile, manifestPath, spritePath)
writeOpeningProfile(profilePath, profile)

const atlas = read(atlasPath)
const regions = new Map(atlas.countries.flatMap(country => country.regions.map(region => [region.id, region])))
for (const id of Object.keys(manifest.flags)) {
  const region = regions.get(id)
  if (!region) throw new Error('No atlas region for verified flag ' + id)
  region.flag = profile.territories[id].flag
  region.flagSprite = profile.territories[id].flagSprite
}
writeFileSync(atlasPath, JSON.stringify(atlas) + '\n')
console.log('Prepared ' + sprite.length + ' regional flag assets.')
