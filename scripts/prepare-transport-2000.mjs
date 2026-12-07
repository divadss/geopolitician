import { readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { parseCsv, readCsv } from './data-csv.mjs'

const [input] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory of historical transport inputs.')

const raw = (file, encoding = 'utf8') => readFileSync(join(input, file), encoding)
const readJson = path => JSON.parse(readFileSync(path, 'utf8'))
const anchors = readJson('data/catalogs/transport-2000-anchors.json')
const exceptions = readJson('data/catalogs/transport-2000-overrides.json')
const countryName = new Intl.DisplayNames('en', { type: 'region' })
const sourceGroups = {
  airport: [
    { name: 'Guimerà et al., November 2000 scheduled air network', url: 'https://www.seeslab.info/downloads/air-transportation-networks/' },
    { name: 'OurAirports public-domain names and airport identifiers', url: 'https://ourairports.com/data/' },
  ],
  port: [
    { name: 'NGA Distances Between Ports, 2001 edition', url: 'https://msi.nga.mil/api/publications/download?key=16694076%2FSFH00000%2FPub151bk.pdf&type=view' },
    { name: 'NGA World Port Index, archived distribution', url: 'https://services9.arcgis.com/j1CY4yzWfwptbTWN/arcgis/rest/services/WorldPortIndex_WFL1/FeatureServer/0' },
  ],
  rail: [{ name: 'Wikidata railway stations with recorded opening dates', url: 'https://www.wikidata.org/wiki/Wikidata:WikiProject_Railways' }],
  canal: [{ name: 'Wikidata canals with recorded opening or inception dates', url: 'https://www.wikidata.org/wiki/Q949819' }],
}

const formatCoordinate = degrees => Number(degrees.toFixed(5))
const region = code => countryName.of(code === 'UK' ? 'GB' : code)
function nearby(left, right, km) {
  const dLat = (left.latitude - right.latitude) * 111.2
  if (Math.abs(dLat) > km) return false
  const dLng = ((left.longitude - right.longitude + 540) % 360 - 180) * 111.2 *
    Math.cos((left.latitude + right.latitude) * Math.PI / 360)
  return dLat * dLat + dLng * dLng < km * km
}

function chooseSites(kind, ranked, limit, mergeRadius) {
  const opening = anchors.filter(site => site.kind === kind)
  const sites = [...opening]
  const ids = new Set(sites.map(site => site.id))
  const countries = new Set()
  const supported = ranked.filter(site => site.latitude >= -80 && site.latitude <= 83 && Math.abs(site.longitude) <= 180)

  // Reserve a place for each represented country, then use the remaining places in rank order.
  for (const spread of [true, false]) {
    for (const { country, score: _score, ...site } of supported) {
      if (sites.length === limit) return sites
      if (ids.has(site.id) || (spread && countries.has(country)) || sites.some(known => nearby(known, site, mergeRadius))) continue
      sites.push(site)
      ids.add(site.id)
      countries.add(country)
    }
  }
  return sites
}

function airports() {
  const present = readCsv(join(input, 'airports.csv'))
    .filter(row => row.icao_code && row.latitude_deg && row.longitude_deg && row.name && /^[A-Z]{2}$/.test(row.iso_country))
    .map(row => ({ ...row, longitude: Number(row.longitude_deg), latitude: Number(row.latitude_deg) }))
  const byIcao = Object.groupBy(present, row => row.icao_code)
  const byIata = Object.groupBy(present.filter(row => row.iata_code), row => row.iata_code)
  const historical = raw('airport_coor.txt', 'latin1').split(/\r?\n/).flatMap(line => {
    const [code, id, lat, lng, city] = line.split('\t')
    if (!/^[A-Z]{3}$/.test(code) || !id || !lat || !lng) return []
    return [{ code, id: id.split('#')[0], city, latitude: Number(lat) / 3600, longitude: Number(lng) / 3600 }]
  })
  const legacyByCode = Object.groupBy(historical, entry => entry.code)
  const degree = new Map()
  for (const line of raw('global-net.dat').trim().split(/\r?\n/)) {
    const [from, to] = line.trim().split(/\s+/)
    if (!degree.has(from)) degree.set(from, new Set())
    degree.get(from).add(to)
  }

  return raw('global-cities.dat').trim().split(/\r?\n/).flatMap(line => {
    const [code, index] = line.split('|')
    const score = degree.get(index)?.size ?? 0
    if (score === 0 || exceptions.excludedAirportCodes.includes(code)) return []
    const legacy = legacyByCode[code] ?? []
    // A code may have moved to a replacement airport. Match the historical coordinates and ICAO identifier before naming it.
    const options = legacy.flatMap(historic => {
      const current = [...(byIcao[historic.id] ?? []), ...(byIata[code] ?? [])]
      const airport = current.find(row => nearby(historic, row, 12))
      return airport ? [{ historic, airport }] : []
    })
    const override = exceptions.airports[code]
    if (override) {
      const site = { ...override, id: 'airport-' + code.toLowerCase(), kind: 'airport', sourceGroup: 'airport', sourceRecord: code, score }
      return [site]
    }
    const option = options.find(pair => pair.airport.iata_code === code) ?? options[0]
    if (!option) return []
    const { airport, historic } = option
    return [{
      id: 'airport-' + code.toLowerCase(), kind: 'airport', name: airport.name,
      location: [airport.municipality, region(airport.iso_country)].filter(Boolean).join(', '),
      latitude: formatCoordinate(historic.latitude), longitude: formatCoordinate(historic.longitude),
      sourceGroup: 'airport', sourceRecord: code, country: airport.iso_country, score,
    }]
  }).sort((a, b) => b.score - a.score || a.id.localeCompare(b.id))
}

function historicalPorts() {
  const coordinate = (degrees, minutes, seconds, side) =>
    (side === 'S' || side === 'W' ? -1 : 1) * (Number(degrees) + Number(minutes) / 60 + Number(seconds) / 3600)
  const header = /^(\p{Lu}[^\r\n]{1,90})\r?\n\((\d+)[˚°](\d+)'(\d+(?:\.\d+)?)"([NS])\.,\s+(\d+)[˚°](\d+)'(\d+(?:\.\d+)?)"([EW])\.\)/gmu
  return [...raw('pub151-raw.txt').matchAll(header)].map(([, title, lat, latMin, latSec, north, lng, lngMin, lngSec, east]) => ({
    name: portKey(title.split(',')[0]),
    latitude: coordinate(lat, latMin, latSec, north),
    longitude: coordinate(lng, lngMin, lngSec, east),
  }))
}

function portKey(name) {
  return name.normalize('NFKD').toUpperCase().replace(/\p{M}/gu, '')
    .replace(/\b(?:PORT OF|PORT|KO|GANG)\b/g, '').replace(/[^A-Z0-9]/g, '')
}

function ports() {
  const period = historicalPorts()
  const harbors = { L: 3, M: 2, S: 1 }
  const depth = 'ABCDEFGHIJKLMNOPQ'
  const unknownDepth = depth.length
  return JSON.parse(raw('ports-archive.json')).features.flatMap(({ attributes: record }) => {
    const country = record.COUNTRY?.trim()
    const size = harbors[record.HARBORSIZE]
    const publishedName = record.PORT_NAME?.trim()
    if (!size || !country || !publishedName || exceptions.excludedPortNames.includes(publishedName)) return []
    const name = publishedName.toLowerCase().replace(/(^|[\s(-])(\p{L})/gu, (_, separator, letter) => separator + letter.toUpperCase())
    const position = { latitude: record.LATITUDE, longitude: record.LONGITUDE }
    const key = portKey(publishedName)
    if (!period.some(historical => (historical.name === key && nearby(historical, position, 25)) || nearby(historical, position, 2))) return []
    const channel = depth.indexOf(record.CHAN_DEPTH)
    const cargo = depth.indexOf(record.CARGODEPTH)
    const score = size * 100 + unknownDepth - Math.min(channel < 0 ? unknownDepth : channel, cargo < 0 ? unknownDepth : cargo)
    return [{
      id: 'port-wpi-' + record.INDEX_NO, kind: 'port', name,
      location: region(country), latitude: formatCoordinate(record.LATITUDE), longitude: formatCoordinate(record.LONGITUDE),
      sourceGroup: 'port', sourceRecord: String(record.INDEX_NO), country, score,
    }]
  }).sort((a, b) => b.score - a.score || a.id.localeCompare(b.id))
}

function datedSites(kind, rows) {
  const records = new Map()
  for (const row of rows) {
    const ref = (row.site ?? row.station)?.match(/\/(Q\d+)$/)?.[1]
    const point = row.location?.match(/^Point\((-?[\d.]+) (-?[\d.]+)\)$/)
    if (!ref || !point || !row.title || !row.countryCode || Number(row.year) > 2000) continue
    const site = {
      id: kind + '-' + ref.toLowerCase(), kind, name: row.title.replace(/ \([^()]*\)$/, ''),
      location: region(row.countryCode), latitude: formatCoordinate(Number(point[2])), longitude: formatCoordinate(Number(point[1])),
      sourceGroup: kind, sourceRecord: ref, country: row.countryCode, score: Number(row.links),
    }
    records.set(ref, site)
  }
  return [...records.values()].sort((a, b) => b.score - a.score || a.id.localeCompare(b.id))
}

function addCanals(rows) {
  return [...exceptions.canals.map(site => ({ ...site, kind: 'canal', sourceGroup: 'canal', score: 100 })), ...datedSites('canal', rows)]
    .filter(site => !/\birrigation\b|\bdrain(?:age)?\b|\bsewer\b/.test(site.name.toLowerCase()))
}

const railFiles = readdirSync(input).filter(file => file === 'rail.csv' || /^stations-[A-Z]{2}\.csv$/.test(file))
const railRows = railFiles.flatMap(file => {
  // A SPARQL timeout can append diagnostics to an otherwise usable stream of completed rows.
  const [header, ...lines] = raw(file).split(/\r?\n/)
  const completed = lines.filter(line => /^https?:\/\/www\.wikidata\.org\/entity\/Q\d+,/.test(line) &&
    /,Point\(-?[\d.]+ -?[\d.]+\),\d+,\d+$/.test(line))
  return parseCsv([header, ...completed].join('\n'), file)
})
const canalRows = readCsv(join(input, 'canal.csv'))
const groups = [
  chooseSites('airport', airports(), 500, 7),
  chooseSites('port', ports(), 500, 12),
  chooseSites('rail', datedSites('rail', railRows), 500, 2),
  chooseSites('canal', addCanals(canalRows), 500, 12),
]
const output = {
  referenceYear: 2000, sourceGroups, sites: groups.flat(),
}
const header = JSON.stringify({ referenceYear: output.referenceYear, sourceGroups }, null, 2).slice(0, -2)
const records = output.sites.map(site => '    ' + JSON.stringify(site)).join(',\n')
writeFileSync('data/catalogs/transport-2000.json', header + ',\n  "sites": [\n' + records + '\n  ]\n}\n')
console.log(Object.fromEntries(groups.map(sites => [sites[0].kind, sites.length])))
