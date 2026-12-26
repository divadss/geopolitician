import { createHash } from 'node:crypto'
import { readFileSync, writeFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { pathToFileURL } from 'node:url'
import { readCsv } from './data-csv.mjs'
import { compareTransportLocations } from './opening-transport-traffic.mjs'

const [directory, baseline = 'data/catalogs/transport-2000.json'] = process.argv.slice(2)
if (!directory) throw new Error('Provide the directory of 1999 transport observations.')
const moduleUrl = path => pathToFileURL(resolve(directory, 'node_modules', path))
const { getDocument } = await import(moduleUrl('pdfjs-dist/legacy/build/pdf.mjs'))
const { default: XLSX } = await import(moduleUrl('xlsx/xlsx.js'))
const year = '1999'
const observations = {}
const inputHashes = new Map()

function input(name) {
  const bytes = readFileSync(resolve(directory, name))
  inputHashes.set(name, createHash('sha256').update(bytes).digest('hex'))
  return bytes
}

function eurostat(name, dimension, filters) {
  const table = JSON.parse(input(name))
  const geography = table.dimension[dimension].category
  const fixed = { freq: 'A', time: year, ...filters }
  const offset = table.id.reduce((index, id, order) => {
    const position = id === dimension ? 0 : table.dimension[id].category.index[fixed[id]]
    if (position === undefined) throw new Error('Missing annual category ' + id + ' in ' + name)
    return index * table.size[order] + position
  }, 0)
  const stride = table.size.slice(table.id.indexOf(dimension) + 1).reduce((a, b) => a * b, 1)
  return Object.entries(geography.index).flatMap(([code, position]) => {
    const key = offset + position * stride
    const value = table.value[key]
    return value > 0 ? [{ code, name: geography.label[code], value, ...(table.status?.[key] && { status: table.status[key] }) }] : []
  })
}

const aviation = (unit, measure, coverage) => eurostat('eu-airports.json', 'rep_airp',
  { unit, tra_meas: measure, schedule: 'TOTAL', tra_cov: coverage })
observations.europeanAirPassengers = aviation('PAS', 'PAS_CRD', 'TOTAL')
observations.europeanInternationalPassengers = aviation('PAS', 'PAS_CRD', 'INTL')
observations.europeanPortTonnes = eurostat('eu-ports-tonnes.json', 'rep_mar', { unit: 'THS_T', direct: 'TOTAL' })
  .filter(row => row.code.includes('_')).map(row => ({ ...row, value: row.value * 1000 }))

function worksheet(name) {
  const workbook = XLSX.read(input(name), { type: 'buffer' })
  const sheet = workbook.Sheets[workbook.SheetNames[0]]
  const rows = XLSX.utils.sheet_to_json(sheet, { header: 1 })
  if (!rows[0][0].includes(year)) throw new Error('Expected the annual 1999 worksheet in ' + name)
  return rows.flatMap(([label, total, commercial]) =>
    typeof label === 'string' && !/^total/i.test(label.trim()) && total > 0
      ? [{ label: label.trim(), total, commercial }] : [])
}
observations.ukAirPassengers = worksheet('uk-09_Terminal_and_Transit_Pax_1999.xls')
  .map(({ label, total }) => ({ label, value: total }))
observations.ukInternationalPassengers = worksheet('uk-10_1_EC_and_Other_lntl_Terminal_Pax_Traffic_1999.xls')
  .map(({ label, total }) => ({ label, value: total }))
observations.ukCommercialMovements = worksheet('uk-03_1_Aircraft_Movements_1999.xls')
  .filter(row => row.commercial > 0).map(({ label, commercial }) => ({ label, value: commercial }))

async function pdfRows(name) {
  const task = getDocument({ data: new Uint8Array(input(name)), verbosity: 0, useSystemFonts: true })
  const rows = []
  try {
    const pdf = await task.promise
    for (let page = 1; page <= pdf.numPages; page++) {
      const { items } = await (await pdf.getPage(page)).getTextContent()
      const lines = Map.groupBy(items.filter(item => item.str?.trim()), item => Math.round(item.transform[5] * 2) / 2)
      for (const [, entries] of [...lines].sort(([a], [b]) => b - a))
        rows.push(entries.sort((a, b) => a.transform[4] - b.transform[4]))
    }
    return rows
  } finally {
    await task.destroy()
  }
}

const number = text => Number(text.replaceAll(',', ''))
const faa = await pdfRows('faa-airports.pdf')
observations.faaBoardings = faa.flatMap(row => {
  const match = row.map(item => item.str.trim()).join(' ')
    .match(/^\d+ ([0-9A-Z]{3,4}) (.+)\([^()]+\)\s+.+?% ([\d,]+)$/)
  if (!match || number(match[3]) === 0) return []
  return [{ code: match[1], name: match[2].trim(), value: number(match[3]) }]
})

const mexico = await pdfRows('mexico-ports.pdf')
const header = mexico.find(row => row.filter(item => item.str === year).length === 2)
const [boxes, tonnes] = header.filter(item => item.str === year).map(item => item.transform[4])
observations.mexicanPortContainers = mexico.flatMap(row => {
  const metric = row.find(item => item.transform[4] >= boxes && item.transform[4] + item.width <= boxes + 38)
  const label = row[0].str.trim()
  if (!metric || !/^[\d,]+$/.test(metric.str.trim()) || !/^[A-Za-z]/.test(label) || /total/i.test(label) || number(metric.str) === 0 ||
      row[0].transform[4] >= boxes || row.every(item => item.transform[4] < tonnes)) return []
  return [{ label: label.replace(/\s*\([^)]*\)$/, ''), value: number(metric.str) }]
})

if (observations.faaBoardings.find(row => row.code === 'ATL')?.value !== 38136866 ||
    observations.ukAirPassengers.find(row => row.label === 'STANSTED')?.value !== 9447258 ||
    observations.mexicanPortContainers.find(row => row.label === 'Altamira')?.value !== 166191)
  throw new Error('Expected opening transport observations were not found.')
const airportArchive = 'https://www.caa.co.uk/data-and-analysis/uk-aviation-market/airports/uk-airport-data/uk-airport-data-1990-2014/'
function source(name, url, definition, file) {
  const sha256 = inputHashes.get(file)
  if (!sha256) throw new Error('Missing published input ' + file)
  return { name, url, definition, sha256 }
}

const sources = {
  faa1999: source('FAA Report C12, CY 1999 comparison column', 'https://www.faa.gov/sites/faa.gov/files/airports/planning_capacity/passenger_allcargo_stats/passenger/cy00_primary_change.pdf',
    'Revenue passenger boardings', 'faa-airports.pdf'),
  caaPassengers1999: source('UK CAA Annual Airport Statistics 1999, table 9', airportArchive,
    'Total terminal and transit passenger traffic', 'uk-09_Terminal_and_Transit_Pax_1999.xls'),
  caaInternational1999: source('UK CAA Annual Airport Statistics 1999, table 10.1', airportArchive,
    'International terminal passengers', 'uk-10_1_EC_and_Other_lntl_Terminal_Pax_Traffic_1999.xls'),
  caaCommercial1999: source('UK CAA Annual Airport Statistics 1999, table 3.1', airportArchive,
    'Commercial air transport movements', 'uk-03_1_Aircraft_Movements_1999.xls'),
  eurostatAviation1999: source('Eurostat airport traffic, avia_paoa, 1999', 'https://ec.europa.eu/eurostat/databrowser/view/avia_paoa/default/table?lang=en',
    'Passengers carried, all schedules, total or international, as reported. Status u means low reliability.', 'eu-airports.json'),
  eurostatCargo1999: source('Eurostat port freight, mar_go_aa, 1999', 'https://ec.europa.eu/eurostat/databrowser/view/mar_go_aa/default/table?lang=en',
    'Gross cargo tonnes, arrivals and departures combined. Thousand-tonne observations converted to tonnes.', 'eu-ports-tonnes.json'),
  mexicoContainers1999: source('AAPA Mexican Port Container Traffic, 1999–2010', 'https://www.aapa-ports.org/files/Statistics/MEXICAN%20PORT%20CONTAINER%20TRAFFIC%201999%20-%202010.pdf#page=1',
    'Calendar-year container throughput in twenty-foot equivalent units from Mexican port authorities', 'mexico-ports.pdf'),
}

const countries = new Intl.DisplayNames('en', { type: 'region' })
const countryName = code => countries.of(({ UK: 'GB', EL: 'GR' })[code] ?? code)
const locationCountry = site => site.location.split(', ').at(-1)
const trimLabel = label => label.replace(/\s*\([a-z]\)$/i, '').trim()
const portName = name => name.normalize('NFKD').replace(/\p{M}/gu, '').toUpperCase()
  .replace(/^PORT OF /, '').replace(/[^A-Z0-9]/g, '')

const ukAirports = new Map(Object.entries({
  ABERDEEN: 'ABZ', 'BELFAST CITY': 'BHD', 'BELFAST INTERNATIONAL': 'BFS', BIRMINGHAM: 'BHX',
  BOURNEMOUTH: 'BOH', BRISTOL: 'BRS', 'CARDIFF WALES': 'CWL', 'EAST MIDLANDS': 'EMA',
  EDINBURGH: 'EDI', EXETER: 'EXT', GATWICK: 'LGW', GLASGOW: 'GLA', GUERNSEY: 'GCI',
  HEATHROW: 'LHR', HUMBERSIDE: 'HUY', INVERNESS: 'INV', 'ISLE OF MAN': 'IOM', JERSEY: 'JER',
  'LEEDS BRADFORD': 'LBA', LIVERPOOL: 'LPL', 'LONDON CITY': 'LCY', LONDONDERRY: 'LDY',
  LUTON: 'LTN', MANCHESTER: 'MAN', NEWCASTLE: 'NCL', NORWICH: 'NWI', PRESTWICK: 'PIK',
  SOUTHAMPTON: 'SOU', STANSTED: 'STN', SUMBURGH: 'LSI', TEESSIDE: 'MME',
}))
const airportAnchors = [
  { code: 'STN', name: 'London Stansted Airport', location: 'Stansted, United Kingdom' },
  { code: 'LGW', name: 'London Gatwick Airport', location: 'Crawley, United Kingdom' },
  { code: 'LTN', name: 'London Luton Airport', location: 'Luton, United Kingdom' },
  { code: 'TXL', archivalId: 'DE-0876', name: 'Berlin Tegel Airport', location: 'Berlin, Germany' },
  { code: 'THF', archivalId: 'DE-0456', name: 'Berlin Tempelhof Airport', location: 'Berlin, Germany' },
  { code: 'SXF', archivalId: 'DE-0440', name: 'Berlin Schönefeld Airport', location: 'Schönefeld, Germany' },
]
const portAnchors = [
  ['marseille', 'Marseille', 'France', 43.30097, 5.36413, 'FR_2FRMRS', 'https://www.marseille-port.fr/index.php/en/national-regular-lines-algeriatunisia'],
  ['trieste', 'Trieste', 'Italy', 45.64939, 13.75794, 'IT_0ITTRS', 'https://www.isprambiente.gov.it/it/amministrazione-trasparente/bandi-di-gara-e-contratti/bandi/7242841578/Capitolato%20Speciale%20d2019appalto%20-%20Allegato%201.pdf/%40%40download/file/Capitolato%20Speciale%20d2019appalto%20-%20Allegato%201.pdf#page=65'],
  ['sines', 'Sines', 'Portugal', 37.95, -8.88333, 'PT_0PTSIE', 'https://www.sines.pt/uploads/document/file/3170/3_-_Caracteriza__o_e_Diagn_stico_-_Volume_III_-_Caracteriza__o_e_Diagn_stico.pdf#page=37'],
  ['altamira', 'Altamira', 'Mexico', 22.48819, -97.88354, 'Altamira', 'https://www.gob.mx/asuntosmaritimosyportuarios/acciones-y-programas/puertos-y-terminales'],
  ['progreso', 'Progreso', 'Mexico', 21.28333, -89.66667, 'Progreso', 'https://sefoet.yucatan.gob.mx/secciones/ver/portuaria'],
]

const sites = JSON.parse(readFileSync(baseline, 'utf8')).sites
const siteIds = new Set(sites.map(site => site.id))
const coordinates = readCsv(resolve(directory, 'ourairports.csv'))
const byIata = new Map(coordinates.filter(row => row.iata_code).map(row => [row.iata_code, row]))
const anchors = [
  ...airportAnchors.map(({ code, archivalId, name, location }) => {
    const airport = archivalId ? coordinates.find(row => row.ident === archivalId) : byIata.get(code)
    if (!airport || !location.endsWith(countryName(airport.iso_country))) throw new Error('Unresolved airport ' + code)
    return {
      id: 'airport-' + code.toLowerCase(), kind: 'airport', name, location,
      latitude: Number(airport.latitude_deg), longitude: Number(airport.longitude_deg),
      sourceRecord: archivalId ?? code, sources: [{ name: 'OurAirports coordinates', url: 'https://ourairports.com/data/' }],
    }
  }),
  ...portAnchors.map(([id, name, location, latitude, longitude, sourceRecord, url]) => ({
    id: 'port-' + id, kind: 'port', name: 'Port of ' + name, location, latitude, longitude,
    sourceRecord, sources: [{ name: name + ' port location', url }],
  })),
]
const mergedSites = [...sites, ...anchors.filter(site => !siteIds.has(site.id))]
const airportIds = new Map(mergedSites.filter(site => site.kind === 'airport').flatMap(site => {
  const aliases = {
    'airport-prague-ruzyne': 'PRG', 'airport-frankfurt': 'FRA', 'airport-hamburg-fuhlsbuettel': 'HAM',
    'airport-london-heathrow': 'LHR', 'airport-los-angeles': 'LAX', 'airport-oslo-gardermoen': 'OSL',
  }
  const code = aliases[site.id] ?? site.id.slice(8).toUpperCase()
  return /^[A-Z0-9]{3}$/.test(code) ? [[code, site]] : []
}))
const europeanAirportIds = new Map(coordinates.filter(row => row.icao_code && row.iata_code).flatMap(row => {
  const site = airportIds.get(row.iata_code)
  if (!site || locationCountry(site) !== countryName(row.iso_country) ||
      !compareTransportLocations(site, { latitude: Number(row.latitude_deg), longitude: Number(row.longitude_deg) }, 12)) return []
  return [[row.iso_country + '_' + row.icao_code, site.id]]
}))
for (const [icao, id] of Object.entries({ DE_EDDB: 'airport-sxf', DE_EDDT: 'airport-txl', DE_EDDI: 'airport-thf' }))
  europeanAirportIds.set(icao, id)

const portIds = Map.groupBy(mergedSites.filter(site => site.kind === 'port'),
  site => locationCountry(site) + ':' + portName(site.name))
const portAliases = new Map()
for (const [id, , location, , , code] of portAnchors)
  if (location !== 'Mexico') portAliases.set(code, 'port-' + id)
const uniquePort = (country, name) => {
  const matches = portIds.get(country + ':' + portName(name))
  return matches?.length === 1 ? matches[0].id : undefined
}

const records = new Map()
function bind(rows, findSite, metric, source) {
  for (const row of rows) {
    const id = findSite(row)
    if (!id) continue
    const values = records.get(id) ?? {}
    // The earlier source has the more specific reporting scope for this metric.
    values[metric] ??= { value: row.value, source, record: row.code ?? row.label, ...(row.status && { status: row.status }) }
    records.set(id, values)
  }
}
const ukAirport = row => {
  const site = airportIds.get(ukAirports.get(trimLabel(row.label)))
  return ['United Kingdom', 'Guernsey', 'Jersey', 'Isle of Man'].includes(locationCountry(site ?? { location: '' }))
    ? site.id : undefined
}
const europeanAirport = row => europeanAirportIds.get(row.code.replace(/^UK_/, 'GB_').replace(/^EL_/, 'GR_'))
bind(observations.ukAirPassengers, ukAirport, 'passengers', 'caaPassengers1999')
bind(observations.ukInternationalPassengers, ukAirport, 'internationalPassengers', 'caaInternational1999')
bind(observations.ukCommercialMovements, ukAirport, 'commercialMovements', 'caaCommercial1999')
bind(observations.europeanAirPassengers, europeanAirport, 'passengers', 'eurostatAviation1999')
bind(observations.europeanInternationalPassengers, europeanAirport, 'internationalPassengers', 'eurostatAviation1999')
bind(observations.faaBoardings, row => {
  const site = airportIds.get(row.code)
  return site && ['United States', 'Puerto Rico', 'Guam', 'U.S. Virgin Islands'].includes(locationCountry(site))
    ? site.id : undefined
}, 'passengerBoardings', 'faa1999')
bind(observations.europeanPortTonnes, row => portAliases.get(row.code) ?? uniquePort(countryName(row.code.slice(0, 2)), row.name),
  'cargoTonnes', 'eurostatCargo1999')
bind(observations.mexicanPortContainers, row => uniquePort('Mexico', row.label), 'containerTeu', 'mexicoContainers1999')

for (const anchor of anchors)
  if (!records.has(anchor.id)) throw new Error('Missing observation for ' + anchor.id)
for (const id of records.keys())
  if (!mergedSites.some(site => site.id === id)) throw new Error('Unresolved transport observation ' + id)
const result = { year: Number(year), sources, anchors, records: Object.fromEntries([...records].sort(([a], [b]) => a.localeCompare(b))) }
const prefix = JSON.stringify({ year: result.year, sources, anchors }, null, 2).slice(0, -2)
const lines = Object.entries(result.records).map(([id, values]) => '    ' + JSON.stringify(id) + ': ' + JSON.stringify(values))
writeFileSync('data/catalogs/transport-observations-1999.json', prefix + ',\n  "records": {\n' + lines.join(',\n') + '\n  }\n}\n')
console.log({ airports: [...records.keys()].filter(id => id.startsWith('airport-')).length,
  ports: [...records.keys()].filter(id => id.startsWith('port-')).length, anchors: anchors.length })
