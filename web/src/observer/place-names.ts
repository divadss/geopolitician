import { shallowRef } from 'vue'
import { prefs, displayCountry, czechName } from './preferences'

import { czechPlaces, czechRegions } from './place-labels'
export { czechPlaces } from './place-labels'

// Some reports contain only a country name. Resolve it against this scenario
// without interpreting a region of the same name (e.g. Georgia) as a country.
const countryIds = shallowRef(new Map<string, string>())
export function indexCountryNames(countries: { id: string; name: string }[]) {
  countryIds.value = new Map(countries.map(country => [country.name, country.id]))
}
export function localCountry(name: string) {
  return prefs.language === 'cs' ? czechName(countryIds.value.get(name)) ?? name : name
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

export function localRegion(region: {id: string; name: string}) {
  return prefs.language === 'cs' ? czechRegions[region.id] ?? localPlace(region.name) : region.name
}

export function localLocation(label: string, countries: {id:string; name:string}[]) {
  if (prefs.language !== 'cs') return label
  return label.split(', ').map(part => {
    const country = countries.find(c => c.name === part)
    return country ? displayCountry(country) : localPlace(part)
  }).join(', ')
}
