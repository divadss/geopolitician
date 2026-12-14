import { prefs, displayCountry } from './preferences'

// Keep source names searchable even when a short local label is displayed.
export const czechPlaces: Record<string,string> = {
  Prague:'Praha', 'Central Bohemia':'Středočeský kraj', 'South Bohemia':'Jihočeský kraj',
  'Budějovický Region':'Budějovický kraj', 'Brněnský Region':'Brněnský kraj',
  'Ostravský Region':'Ostravský kraj', 'Jihlavský Region':'Jihlavský kraj',
  'Prague-Ruzyně':'Praha-Ruzyně', 'Prague-Ruzyně Airport':'Letiště Praha-Ruzyně',
  'Prague Main Railway Station':'Praha hlavní nádraží', 'Ostravský Region air terminal':'Letiště Ostravského kraje',
  Vienna:'Vídeň', Wien:'Vídeň', Warsaw:'Varšava', Warszawa:'Varšava', Berlin:'Berlín',
  Munich:'Mnichov', München:'Mnichov', Dresden:'Drážďany', Leipzig:'Lipsko', Nuremberg:'Norimberk',
  Paris:'Paříž', London:'Londýn', Rome:'Řím', Roma:'Řím', Venice:'Benátky', Milan:'Milán',
  Budapest:'Budapešť', Krakow:'Krakov', 'Kraków':'Krakov', Wroclaw:'Vratislav', 'Wrocław':'Vratislav',
  Brussels:'Brusel', Moscow:'Moskva', Kyiv:'Kyjev', Kiev:'Kyjev', Athens:'Atény', Bucharest:'Bukurešť',
  'Moscow Oblast':'Moskevská oblast', 'Kyiv Oblast':'Kyjevská oblast', 'Altai Krai':'Altajský kraj',
  'Altai Republic':'Altajská republika', 'Almaty Region':'Almatinská oblast',
  Copenhagen:'Kodaň', Lisbon:'Lisabon', Beijing:'Peking', Tokyo:'Tokio', Cairo:'Káhira',
}
export function localPlace(name:string) {
  return prefs.language === 'cs' && Object.hasOwn(czechPlaces,name) ? czechPlaces[name]! : name
}

export function localLocation(label: string, countries: {id:string; name:string}[]) {
  if (prefs.language !== 'cs') return label
  return label.split(', ').map(part => {
    const country = countries.find(c => c.name === part)
    return country ? displayCountry(country) : localPlace(part)
  }).join(', ')
}
