import { readFileSync, writeFileSync } from 'node:fs'

const catalog = JSON.parse(readFileSync(new URL('../data/catalogs/airport-traffic-1999.json', import.meta.url), 'utf8'))
const portCatalog = JSON.parse(readFileSync(new URL('../data/catalogs/port-throughput-1999.json', import.meta.url), 'utf8'))
export const openingAirportTrafficSources = [
  catalog.source,
  { name: 'OurAirports public-domain airport coordinates', url: 'https://ourairports.com/data/' },
]
export const openingAirportAnchors = Object.entries(catalog.airports).flatMap(([id, entry]) => {
  const { name, location, latitude, longitude } = entry
  if (!location) return []
  return [{ id, kind: 'airport', name, location, latitude, longitude, sourceGroup: 'airport-traffic-1999', sourceRecord: id.slice(8).toUpperCase() }]
})
export const openingPortTrafficSources = [
  portCatalog.source,
  { name: 'NGA World Port Index representative port locations', url: 'https://msi.nga.mil/Publications/WPI' },
]
export const openingPortAnchors = Object.entries(portCatalog.ports).flatMap(([id, entry]) => {
  const { name, location, latitude, longitude } = entry
  if (!location) return []
  return [{ id, kind: 'port', name, location, latitude, longitude, sourceGroup: 'port-throughput-1999', sourceRecord: name }]
})

export function withOpeningAirportTraffic(sites) {
  const result = sites.map(site => {
    const observed = catalog.airports[site.id]
    if (!observed || site.kind !== 'airport') return site
    const { name, passengers, internationalPassengers, movements } = observed
    return {
      ...site, ...(name && { name }),
      traffic: { year: catalog.year, passengers, internationalPassengers, movements },
    }
  })
  const measured = new Set(result.filter(site => site.traffic).map(site => site.id))
  for (const id of Object.keys(catalog.airports)) {
    if (!measured.has(id)) throw new Error('Missing airport in the opening traffic report: ' + id)
  }
  return result
}

export function withOpeningPortTraffic(sites) {
  const unresolved = new Set(Object.keys(portCatalog.ports))
  const result = sites.map(site => {
    const observed = portCatalog.ports[site.id]
    if (!observed || site.kind !== 'port') return site
    unresolved.delete(site.id)
    const { name, containerTeu } = observed
    return { ...site, ...(name && { name }), containerThroughput: { year: portCatalog.year, containerTeu } }
  })
  if (unresolved.size) throw new Error('Missing ports in the opening traffic report: ' + [...unresolved].join(', '))
  return result
}

export function compareTransportLocations(left, right, km) {
  const dLat = (left.latitude - right.latitude) * 111.2
  if (Math.abs(dLat) > km) return false
  const dLng = ((left.longitude - right.longitude + 540) % 360 - 180) * 111.2 *
    Math.cos((left.latitude + right.latitude) * Math.PI / 360)
  return dLat * dLat + dLng * dLng < km * km
}

function observations() {
  return JSON.parse(readFileSync(new URL('../data/catalogs/transport-observations-1999.json', import.meta.url), 'utf8'))
}

// The port-wide series includes transshipment. Never add TEU, bunker sales or vessel GT to cargo tonnes.
function singaporeCargo(year) {
  const file = new URL('../data/research/inbox/m3-port-capacity/singapore-mpa-cargo-containers-and-port-activity-1999-2001/packet.json', import.meta.url)
  const data = JSON.parse(readFileSync(file, 'utf8'))
  const rows = new Map(data.records.map(r => [r.id, r]))
  function amount(date, key, unit = 'metric_tonne') {
    const row = rows.get(`sgp-mpa-${date}-${key}`)
    if (row?.subject.id !== 'port-singapore' || row.status !== 'documented' || row.unit !== unit ||
        !Number.isSafeInteger(row.value) || row.value <= 0) throw new Error('Invalid MPA observation ' + date + ' ' + key)
    return row.value
  }
  for (const y of [1999, 2000, 2001]) {
    const dates = Array.from({ length: 12 }, (_, i) => y + '-' + String(i + 1).padStart(2, '0'))
    for (const key of ['cargo-throughput-total', 'general-cargo-throughput-total', 'bulk-throughput-total',
      'containers-throughput', 'bunkers-sales']) {
      const unit = key === 'containers-throughput' ? 'TEU' : 'metric_tonne'
      const total = dates.reduce((sum, date) => sum + amount(date, key, unit), 0)
      if (Math.abs(total - amount(y, key, unit)) > 200) throw new Error(`MPA monthly discrepancy: ${key} ${y}`)
    }
    for (const date of dates) {
      const total = amount(date, 'cargo-throughput-total')
      const byType = amount(date, 'general-cargo-throughput-total') + amount(date, 'bulk-throughput-total')
      const byOil = amount(date, 'oil-in-bulk-throughput-total') + amount(date, 'non-oil-throughput-total')
      if (Math.max(Math.abs(byType - total), Math.abs(byOil - total)) > 100)
        throw new Error('MPA cargo components disagree in ' + date)
    }
  }
  const source = data.sources.find(s => s.id === 'mpa-annual')
  const sha256 = source.edition.match(/[a-f0-9]{64}$/)?.[0]
  if (data.state !== 'ready' || !sha256 || year !== 1999) throw new Error('Missing opening MPA source')
  return {
    observation: { value: amount(year, 'cargo-throughput-total'), source: 'mpa1999', record: 'M650381 Total Cargo 1999' },
    source: { name: source.title, url: source.url,
      definition: 'Singapore port cargo throughput, including transshipment. Thousand tonnes converted to tonnes.', sha256 },
  }
}

export function withTransportObservations(baseline) {
  const { year, sources, records, anchors } = observations()
  const singapore = singaporeCargo(year)
  records['port-singapore'] = { ...records['port-singapore'], cargoTonnes: singapore.observation }
  const measurementSources = {
    icao1999: { ...catalog.source, definition: 'Reported passenger traffic and aircraft movements' },
    unctad1999: { ...portCatalog.source, definition: 'Calendar-year container throughput in twenty-foot equivalent units' },
    ...sources,
    mpa1999: singapore.source,
  }
  const { sites: originalSites } = baseline
  const extraSites = []
  const replaced = new Set()
  const regions = Map.groupBy(originalSites, site => site.kind + ':' + site.location.split(', ').at(-1))
  for (const anchor of anchors) {
    if (originalSites.some(site => site.id === anchor.id)) continue
    // Keep the map density and retain every location's last representative for each mode.
    const removable = originalSites.findLast(site => site.kind === anchor.kind && !site.sources && !site.traffic &&
      !site.containerThroughput && !site.cargoThroughput && !records[site.id] && !replaced.has(site.id) &&
      regions.get(site.kind + ':' + site.location.split(', ').at(-1)).some(other => other !== site && !replaced.has(other.id)))
    if (!removable) throw new Error('No space for measured transport anchor ' + anchor.id)
    replaced.add(removable.id)
    extraSites.push(anchor)
  }
  const sites = [...originalSites.filter(site => !replaced.has(site.id)), ...extraSites].map(site => {
    const measurements = records[site.id] ?? {}
    if (site.kind === 'airport') {
      const { traffic } = site
      const original = catalog.airports[site.id]
      const evidence = { ...traffic?.evidence }
      const values = { ...traffic }
      for (const metric of ['passengers', 'internationalPassengers', 'movements', 'passengerBoardings', 'commercialMovements']) {
        const observed = measurements[metric]
        if (original?.[metric] > 0) evidence[metric] = { source: 'icao1999', record: site.id }
        else if (values[metric] == null && observed) {
          const { value, ...reference } = observed
          values[metric] = value
          evidence[metric] = reference
        }
      }
      return Object.keys(evidence).length ? { ...site, traffic: { year, ...values, evidence } } : site
    }
    if (site.kind !== 'port') return site
    const updated = { ...site }
    if (portCatalog.ports[site.id]) {
      updated.containerThroughput = {
        ...site.containerThroughput, evidence: { source: 'unctad1999', record: site.id },
      }
    } else if (measurements.containerTeu) {
      const { value, ...evidence } = measurements.containerTeu
      updated.containerThroughput = { year, containerTeu: value, evidence }
    }
    if (measurements.cargoTonnes) {
      const { value, ...evidence } = measurements.cargoTonnes
      updated.cargoThroughput = { year, cargoTonnes: value, evidence }
    }
    return updated
  })
  return { referenceYear: baseline.referenceYear, sourceGroups: baseline.sourceGroups, measurementSources, sites }
}

export function writeTransportCatalog(file, { sites, ...metadata }) {
  const header = JSON.stringify(metadata, null, 2).slice(0, -2)
  const rows = sites.map(site => '    ' + JSON.stringify(site)).join(',\n')
  writeFileSync(file, header + ',\n  "sites": [\n' + rows + '\n  ]\n}\n')
}
