import { readFileSync, writeFileSync } from 'node:fs'
import { gunzipSync } from 'node:zlib'
import { parseCsv } from './data-csv.mjs'

const input = process.argv[2]
if (!input) throw new Error('Provide the WPP2024 Demographic Indicators Medium CSV or CSV.GZ file.')

const year = 2000
const file = readFileSync(input)
const contents = input.endsWith('.gz') ? gunzipSync(file) : file
const areas = Object.create(null)
for (const row of parseCsv(contents.toString('utf8'), input)) {
  if (Number(row.Time) !== year || row.LocTypeName !== 'Country/Area' || !row.ISO3_code) continue
  const { ISO3_code: id, Location: name, CBR, CDR } = row
  const birthRate = Number(CBR)
  const deathRate = Number(CDR)
  if (Object.hasOwn(areas, id) || !name || CBR == null || CDR == null ||
      !Number.isFinite(birthRate) || birthRate < 0 || !Number.isFinite(deathRate) || deathRate < 0) {
    throw new Error('Invalid 2000 demographic estimate for ' + id)
  }
  areas[id] = { name, birthsPerThousand: birthRate, deathsPerThousand: deathRate }
}
if (Object.keys(areas).length !== 237) throw new Error('Expected 237 country and area estimates from WPP 2024.')

const catalog = {
  year,
  publication: 'United Nations, Department of Economic and Social Affairs, Population Division. World Population Prospects 2024.',
  source: 'https://population.un.org/wpp/',
  license: 'https://creativecommons.org/licenses/by/3.0/igo/',
  governmentAreas: { KOS: 'XKX', PSX: 'PSE', SAH: 'ESH' },
  regionAreas: {
    'FR-GF': 'GUF', 'FR-GP': 'GLP', 'FR-MQ': 'MTQ', 'FR-RE': 'REU', 'FR-YT': 'MYT',
    'NL-BQ1': 'BES', 'NL-BQ2': 'BES', 'NL-BQ3': 'BES',
    'SS-BN': 'SSD', 'SS-BW': 'SSD', 'SS-EC': 'SSD', 'SS-EE': 'SSD', 'SS-EW': 'SSD',
    'SS-JG': 'SSD', 'SS-LK': 'SSD', 'SS-NU': 'SSD', 'SS-UY': 'SSD', 'SS-WR': 'SSD',
  },
  areas: Object.fromEntries(Object.entries(areas).sort(([first], [second]) => first.localeCompare(second, 'en'))),
}
writeFileSync(new URL('../data/catalogs/vital-rates-2000.json', import.meta.url), JSON.stringify(catalog, null, 2) + '\n')
