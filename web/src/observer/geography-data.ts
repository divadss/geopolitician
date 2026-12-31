import { request, type AtlasCountry, type CivilTerminalView, type HistoricalInfrastructure, type HistoricalTransportSite } from '../api'
import { mapAsset } from '../map-assets'
import { sitePosition, terminalPosition } from '../port-points'

export type Place = { properties: { id: string; name: string; territory: string; aliases?: string[] }; geometry: { coordinates: [number, number] } }
const cities = new Map<string, Promise<Place[]>>()
const infrastructure = new Map<string, Promise<HistoricalInfrastructure>>()

// The historical port catalogue uses short names and sometimes names a territory.
const portCountries: Record<string, string> = {
  China: 'CHN', 'United States': 'USA', Türkiye: 'TUR', 'Côte d’Ivoire': 'CIV', 'St. Helena': 'GBR',
  'Christmas Island': 'AUS', 'Antigua & Barbuda': 'ATG', 'Trinidad & Tobago': 'TTO', Bahamas: 'BHS',
  'Congo - Brazzaville': 'COG', 'Congo - Kinshasa': 'COD', 'U.S. Virgin Islands': 'USA',
  'St. Lucia': 'LCA', 'St. Vincent & Grenadines': 'VCT', 'Caribbean Netherlands': 'NLD', 'Myanmar (Burma)': 'MMR',
}

export function distanceKm(site: Pick<HistoricalTransportSite, 'latitude'|'longitude'>, terminal: CivilTerminalView['terminal']) {
  const radians = Math.PI / 180
  const a = Math.sin((terminal.latitude - site.latitude) * radians / 2) ** 2 +
    Math.cos(site.latitude * radians) * Math.cos(terminal.latitude * radians) *
    Math.sin((terminal.longitude - site.longitude) * radians / 2) ** 2
  return 2 * 6371 * Math.asin(Math.min(1, Math.sqrt(a)))
}

export function nearbyPorts(site: HistoricalTransportSite, terminals: CivilTerminalView[], countries: AtlasCountry[],
  index: Map<string, { country: AtlasCountry }>) {
  site = sitePosition(site)
  const place = site.location.split(', ').at(-1)!
  const home = countries.find(c => c.name === place)?.id ?? portCountries[place]
    ?? countries.find(c => c.regions.some(r => r.name === place))?.id
  const nearby = terminals.flatMap(row => {
    const terminal = terminalPosition(row.terminal)
    if (terminal?.mode !== 'port') return []
    const country = index.get(terminal.regionId)?.country
    if (!country) return []
    const km = distanceKm(site, terminal)
    return km <= 250 ? [{ terminal, country, km, domestic: home ? country.id === home : undefined }] : []
  }).sort((a, b) => a.km - b.km)
  // Keep the closest domestic option first, even when the foreign port is closer.
  return [nearby.find(p => p.domestic), nearby.find(p => !p.domestic)].filter(p => p !== undefined)
}

// Only the static atlas is shared. Never cache live or historical simulation state here.
export function loadPlaces(earth: boolean) {
  const path = mapAsset(earth ? 'places.geojson' : 'fiction/places.geojson')
  let value = cities.get(path)
  if (!value) {
    value = fetch(path).then(async response => {
      if (!response.ok) throw Error('Atlas HTTP ' + response.status)
      return (await response.json()).features as Place[]
    }).catch(error => { cities.delete(path); throw error })
    cities.set(path, value)
  }
  return value
}
export function loadInfrastructure(id: string) {
  let value = infrastructure.get(id)
  if (!value) {
    value = request<HistoricalInfrastructure>('/' + encodeURIComponent(id) + '/infrastructure')
      .catch(error => { infrastructure.delete(id); throw error })
    infrastructure.set(id, value)
  }
  return value
}
