import { shallowRef } from 'vue'
import { prefs, displayCountry } from './preferences'

import { czechPlaces, czechRegions } from './place-labels'
export { czechPlaces } from './place-labels'

// Some reports contain only a country name. Resolve it against this scenario
// without interpreting a region of the same name (e.g. Georgia) as a country.
const countryIds = shallowRef(new Map<string, string>())
type Place = { id: string; name: string }
const places = shallowRef<ReadonlyMap<string, { country: Place; region?: Place }>>()
export function indexCountryNames(countries: Place[], atlas: ReadonlyMap<string, { country: Place; region?: Place }>) {
  countryIds.value = new Map(countries.map(country => [country.name, country.id]))
  places.value = atlas
}
export function countryOfPlace(id: string) {
  return places.value?.get(id)?.country
}
export function localTerritory(id: string) {
  const place = places.value?.get(id)
  return place ? place.region ? localRegion(place.region) : displayCountry(place.country) : id
}
export function localCountry(name: string) {
  const id = countryIds.value.get(name)
  return id ? displayCountry({ id, name }) : name
}

// A country name can itself include " and ". Only split a bilateral title
// where both full names resolve in the current atlas.
export function countryPair(names: string) {
  const join = ' and '
  for (let i = names.indexOf(join); i > 0; i = names.indexOf(join, i + join.length)) {
    const first = names.slice(0, i), second = names.slice(i + join.length)
    if (countryIds.value.has(first) && countryIds.value.has(second))
      return [localCountry(first), localCountry(second)]
  }
}

export function localPlace(name:string): string {
  if (prefs.language !== 'cs') return name
  if (Object.hasOwn(czechPlaces, name)) return czechPlaces[name]!
  if (name.endsWith(' landing')) return 'Přístaviště ' + localPlace(name.slice(0, -8))
  if (name.startsWith('Caspian Sea ')) return name.replace('Caspian Sea ', 'Kaspické moře ')
  if (/^Port of /i.test(name)) return 'Přístav ' + localPlace(name.slice(8))
  if (name.endsWith(' International Airport')) return 'Mezinárodní letiště ' + localPlace(name.slice(0, -22))
  if (name.endsWith(' Airport')) return 'Letiště ' + localPlace(name.slice(0, -8))
  if (name.endsWith(' air terminal')) return 'Letiště ' + localPlace(name.slice(0, -13))
  return name
}

// Key by the immutable region object, so a new atlas or renamed region cannot
// inherit the label of an earlier scenario with the same ID.
const regionNames = new WeakMap<object, string>()
export function localRegion(region: {id: string; name: string}) {
  if (prefs.language !== 'cs') return region.name
  const cached = regionNames.get(region)
  if (cached) return cached
  const name = czechRegions[region.id] ?? localPlace(region.name)
  regionNames.set(region, name)
  return name
}

type NamedCountry = { id: string; name: string; flag?: string | null }
const locations = new WeakMap<NamedCountry[], Map<string, string>>()
export function localLocation(label: string, countries: NamedCountry[]) {
  if (prefs.language !== 'cs') return label
  let names = locations.get(countries)
  if (!names) {
    names = new Map()
    for (const country of countries) {
      if (!names.has(country.name)) names.set(country.name, displayCountry(country))
    }
    locations.set(countries, names)
  }
  return label.split(', ').map(part => names.get(part) ?? localPlace(part)).join(', ')
}
