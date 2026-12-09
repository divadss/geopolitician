import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'

const [input, output = 'data/catalogs/flag-reference-1999.json'] = process.argv.slice(2)
if (!input) throw new Error('Provide the 1999 CIA World Factbook plain-text edition.')
const source = readFileSync(input)
const scenario = JSON.parse(readFileSync('data/scenarios/00-world.json', 'utf8'))
const profile = JSON.parse(readFileSync('data/catalogs/world-2000-profile.json', 'utf8'))
const titleById = {
  BHS: 'Bahamas, The', CHN: 'China', COG: 'Congo, Republic of the',
  COD: 'Congo, Democratic Republic of the', CZE: 'Czech Republic', CIV: "Cote d'Ivoire",
  FSM: 'Micronesia, Federated States of', GMB: 'Gambia, The', HKG: 'Hong Kong',
  KOR: 'Korea, South', PRK: 'Korea, North', MKD: 'Macedonia, The Former Yugoslav Republic of',
  MMR: 'Burma', SRB: 'Serbia and Montenegro', STP: 'Sao Tome and Principe', SWZ: 'Swaziland',
  USA: 'United States', VAT: 'Holy See (Vatican City)', VNM: 'Vietnam', TUR: 'Turkey',
}
const archive = new Map()
const sections = source.toString('utf8').replaceAll('\r\n', '\n').split(/^@/m).slice(1)
for (const section of sections) {
  const title = section.slice(0, section.indexOf('\n')).trim()
  const match = /^Flag description: ([\s\S]+?)(?:\n\s*\n|$)/m.exec(section)
  if (match) archive.set(title, match[1].replace(/\s+/g, ' ').trim())
}
const territories = {}
for (const country of scenario.countries.filter(country => profile.nuclearPolicies[country.id])) {
  const title = titleById[country.id] ?? country.name
  const description = archive.get(title)
  if (description) territories[country.id] = { title, description }
}
if (Object.keys(territories).length < 190) throw new Error('The archived flag descriptions are incomplete.')
writeFileSync(output, JSON.stringify({
  source: {
    name: 'Central Intelligence Agency · The 1999 World Factbook',
    url: 'https://www.gutenberg.org/ebooks/27676',
    version: '1999 edition, Project Gutenberg transcription',
    license: 'US public domain',
    sha256: createHash('sha256').update(source).digest('hex'),
  },
  territories: Object.fromEntries(Object.entries(territories).sort(([a], [b]) => a.localeCompare(b))),
}, null, 2) + '\n')
console.log(`Collected ${Object.keys(territories).length} period flag descriptions.`)
