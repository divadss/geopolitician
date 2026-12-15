import { prefs, displayCountry } from './preferences'

import { czechPlaces } from './place-labels'
export { czechPlaces } from './place-labels'

export function localPlace(name:string): string {
  if (prefs.language === 'cs' && name.endsWith(' landing')) return 'Přístaviště ' + localPlace(name.slice(0, -8))
  if (prefs.language === 'cs' && name.startsWith('Caspian Sea ')) return name.replace('Caspian Sea ', 'Kaspické moře ')
  return prefs.language === 'cs' && Object.hasOwn(czechPlaces,name) ? czechPlaces[name]! : name
}

// A regional name can also identify its capital. Keep city labels unchanged.
const czechRegions: Record<string, string> = {
  'CZ-32': 'Plzeňský kraj', 'CZ-41': 'Karlovarský kraj', 'CZ-42': 'Ústecký kraj',
  'CZ-51': 'Liberecký kraj', 'CZ-52': 'Královéhradecký kraj', 'CZ-53': 'Pardubický kraj',
  'CZ-71': 'Olomoucký kraj', 'CZ-72': 'Zlínský kraj',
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
