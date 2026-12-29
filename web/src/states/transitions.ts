import { tx } from './catalog'

const routes: Record<string, [string, string, string, string]> = {
  referendum: ['National referendum', 'Celostátní referendum', 'A popular vote backs the new constitution. Opponents may protest.', 'Voliči schválí novou ústavu. Odpůrci změny mohou svolat protesty.'],
  assembly: ['Constitutional agreement', 'Ústavní dohoda', 'Parliament adopts a negotiated settlement. A strike can undermine support.', 'Sněmovna schválí dohodnutou ústavu. Stávka může oslabit podporu nové vlády.'],
  congress: ['Party congress', 'Mimořádný sjezd', 'The governing party rewrites the rules. Dissent can spill into the streets.', 'Vládní strana prosadí změnu pravidel. Nesouhlas se může přenést do ulic.'],
  uprising: ['Popular uprising', 'Lidové povstání', 'A popular movement takes office. Strikes or a split in the army may follow.', 'Vládu převezme občanské hnutí. Hrozí stávky či rozkol ve velení armády.'],
  coup: ['Military coup', 'Vojenský převrat', 'The army replaces the government. Public support falls and officers may split.', 'Armáda svrhne vládu. Klesne podpora veřejnosti a část důstojníků může odmítnout poslušnost.'],
}
export function eventName(id: string) {
  const item = routes[id]
  return item ? tx(item[0], item[1]) : tx('Constitutional reform', 'Ústavní reforma')
}
export function consequence(id: string) {
  const item = routes[id]
  return item ? tx(item[2], item[3]) : ''
}
export const riskName = (id: string) => id === 'high' ? tx('High', 'Vysoké') :
  id === 'medium' ? tx('Moderate', 'Střední') : tx('Low', 'Nízké')
export const incidentName = (id: string) => id === 'armySplit' ? tx('Military leadership split', 'Rozkol ve velení armády') :
  id === 'generalStrike' ? tx('General strike', 'Generální stávka') : tx('Protests against the government', 'Protesty proti vládě')
export const incidentEffect = (id: string) => id === 'armySplit'
  ? tx('Some officers rejected the new government. Military loyalty and public support fell.',
    'Část důstojníků odmítla novou vládu. Klesla loajalita armády i podpora veřejnosti.')
  : id === 'generalStrike'
    ? tx('A strike disrupted work and protests intensified. The government lost support.',
      'Stávka narušila práci a protesty zesílily. Vláda ztratila podporu.')
    : tx('Protests reduced public support and the political capital of the new leadership.',
      'Protesty snížily podporu vlády a politický kapitál nového vedení.')
