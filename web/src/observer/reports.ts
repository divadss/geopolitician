import { t } from './locale'
import { localCountry, localPlace, localTerritory } from './place-names'
import { prefs } from './preferences'

// Published reports include values formatted by the simulation in invariant culture.
// Only translate complete, known sentences. Keep unknown reports and source notes intact.
const decimal = (n: string) => n.replaceAll(',', '\u00a0').replace('.', ',')
const date = new Intl.DateTimeFormat('cs-CZ', { dateStyle: 'long', timeZone: 'UTC' })

export function agreementStatus(status: string) {
  if (prefs.language === 'cs') {
    if (status === 'In force') return 'V platnosti'
    if (status === 'Withdrawn') return 'Odstoupení od smlouvy'
    if (status === 'Acceded') return 'Přistoupení ke smlouvě'
  }
  return t(status)
}

export function reportText(text: string) {
  if (prefs.language === 'cs' && text.startsWith('Support for ')) {
    const strain = /^Support for (.+) is under strain[.]$/.exec(text)
    if (strain) return t(strain[1]!) + ' · Podpora slábne.'
  }
  const claim = /^([\w-]+) → ([\w-]+) · (Pending|Accepted|Refused|Withdrawn)$/.exec(text)
  if (claim) {
    const status = prefs.language === 'cs' && claim[3] === 'Withdrawn' ? 'Staženo' : t(claim[3]!)
    return localTerritory(claim[1]!) + ' → ' + localTerritory(claim[2]!) + ' · ' + status
  }
  // The permanent journal keeps stable IDs even after the map report expires.
  if (text.includes(' moved to ') || text.includes(' dispatched to ')) {
    const move = /^([\d.]+) (warheads|t of ammunition) (moved|dispatched) to (\S+)\.$/.exec(text)
    if (move) {
      const target = localTerritory(move[4]!)
      const single = move[2] === 'warheads' && move[1] === '1'
      if (prefs.language !== 'cs') return move[1] + ' ' + (single ? 'warhead' : move[2]) + ' ' + move[3] + ' to ' + target + '.'
      const sent = move[3] === 'dispatched'
      const what = move[2] === 'warheads' ? (sent ? 'Odeslané hlavice' : 'Přesunuté hlavice') :
        (sent ? 'Odeslaná munice' : 'Přesunutá munice')
      return what + ' · ' + decimal(move[1]!) + (move[2] === 'warheads' ? '' : ' t') + ' · Cíl přesunu → ' + target
    }
  }
  if (text.startsWith('Defenders destroyed ')) {
    const stock = /^Defenders destroyed ([\d.]+) t\. (\S+) (recovered|is inspecting) ([\d.]+) t\. ([\d.]+) t were abandoned\.$/.exec(text)
    if (stock) {
      const recipient = localTerritory(stock[2]!)
      if (prefs.language !== 'cs') return text.replace(' ' + stock[2] + ' ', ' ' + recipient + ' ')
      const what = stock[3] === 'recovered' ? 'Ukořistěná munice' : 'Munice předaná ke kontrole'
      return 'Obránci zničili ' + decimal(stock[1]!) + ' t munice. ' + what + ' (' + recipient + ') · ' +
        decimal(stock[4]!) + ' t. Bez využití zůstalo ' + decimal(stock[5]!) + ' t.'
    }
  }
  if (text.startsWith('New destination · ')) return t('New destination') + ' · ' + localTerritory(text.slice('New destination · '.length))
  if (text.endsWith(' of captured ammunition for use.') || text.endsWith(' t of ammunition.')) {
    const change = /^(\S+) (cleared|recovered) ([\d.]+) t of (?:captured ammunition for use|ammunition)\.$/.exec(text)
    if (change) {
      const owner = localTerritory(change[1]!)
      if (prefs.language !== 'cs') return owner + text.slice(change[1]!.length)
      return owner + ' · ' + t(change[2] === 'cleared' ? 'Cleared for use' : 'Stock recovered') + ' · ' + decimal(change[3]!) + ' t'
    }
  }
  if (prefs.language !== 'cs') return text
  const disruption = /^Alternative routes carried USD ([\d.,]+) million\. USD ([\d.,]+) million remained unshipped\.$/.exec(text)
  if (disruption) return 'Po náhradních trasách se přepravilo zboží za ' + decimal(disruption[1]!) +
    ' mil. USD. Na odeslání čeká zboží za ' + decimal(disruption[2]!) + ' mil. USD.'
  const relief = /^([\w-]+) delivered ([\d.,]+) food units by sea to ([\w-]+)\.$/.exec(text)
  if (relief) return localTerritory(relief[1]!) + ' → ' + localTerritory(relief[3]!) +
    ' · Po moři dorazilo ' + decimal(relief[2]!) + ' jednotek potravinové pomoci.'
  const label = t(text)
  if (label !== text) return label

  const partner = ' Do stejného děje vstupuje také '
  const split = text.lastIndexOf(partner)
  if (split >= 0 && text.endsWith('.')) {
    const start = split + partner.length
    const name = text.slice(start, -1)
    return text.slice(0, start) + localPlace(localCountry(name)) + '.'
  }

  let match = /^([\d,]+) residents moved from (\S+) to (\S+)\.$/.exec(text)
  if (match) return 'Stěhování obyvatel · ' + localTerritory(match[2]!) + ' → ' + localTerritory(match[3]!) + ' · počet osob ' + decimal(match[1]!)
  match = /^([\d,]+) returned to military service and ([\d,]+) returned to civilian life\.$/.exec(text)
  if (match) return 'Zpět do služby · ' + decimal(match[1]!) + ' · Návrat do civilu · ' + decimal(match[2]!)
  match = /^([\d,]+) died and ([\d,]+) entered recovery\.$/.exec(text)
  if (match) return 'Zemřelí · ' + decimal(match[1]!) + ' · Nově v léčení · ' + decimal(match[2]!)
  match = /^([\d,]+) reservists called up\.$/.exec(text)
  if (match) return 'Počet povolaných záložníků · ' + decimal(match[1]!)
  match = /^The scenario records ([\d,]+) deaths and ([\d,]+) injuries this month\.$/.exec(text)
  if (match) return 'Za tento měsíc · ' + decimal(match[1]!) + ' úmrtí a ' + decimal(match[2]!) + ' zranění.'
  match = /^([\d,]+) residents moved to a host region and ([\d,]+) returned home\.$/.exec(text)
  if (match) return 'Přesídlení do jiného regionu · ' + decimal(match[1]!) + ' · Návrat domů · ' + decimal(match[2]!)
  match = /^Banks paid ([\d,.]+) million in their accounting currency from available liquidity\.$/.exec(text)
  if (match) return 'Banky z dostupných prostředků vyplatily ' + decimal(match[1]!) + ' mil. ve své účetní měně.'
  match = /^Investors subscribed ([\d,.]+) million in new bank equity\.$/.exec(text)
  if (match) return 'Investoři upsali nový bankovní kapitál ve výši ' + decimal(match[1]!) + ' mil.'
  match = /^(.+): weather changed aggregate food production by ([+\-\d.]+)\s*% across ([\d,]+) regions\.$/.exec(text)
  if (match) return localPlace(localCountry(match[1]!)) + ' · Vliv počasí na produkci potravin · ' + decimal(match[2]!) + ' % · Počet regionů · ' + decimal(match[3]!)
  match = /^The government imposed a surcharge on (machinery|vehicles|electronics|metals)\. ([\w-]+) supplied ([\d.]+)\s*% of industrial imports\. Domestic jobs and the cabinet's trade policy informed the decision\.$/.exec(text)
  if (match) {
    const sector = { machinery:'stroje', vehicles:'vozidla', electronics:'elektroniku', metals:'kovy' }[match[1]!]
    return 'Vláda zavedla celní přirážku na ' + sector + '. Podíl dodavatele ' + localTerritory(match[2]!) +
      ' na průmyslovém dovozu činil ' + decimal(match[3]!) + ' %. Při rozhodování vláda zohlednila domácí zaměstnanost a obchodní politiku.'
  }
  match = /^The partner introduced a 10% duty on (machinery|vehicles|electronics|metals) in response\.$/.exec(text)
  if (match) return 'Partner v reakci zavedl 10% clo. Odvětví · ' + t(match[1]![0]!.toUpperCase() + match[1]!.slice(1))
  match = /^No deal was reached\. The two surcharges now stand at ([\d.]+)\s*% and ([\d.]+)\s*%\.$/.exec(text)
  if (match) return 'Dohoda nevznikla. Přirážky nyní činí ' + decimal(match[1]!) + ' % a ' + decimal(match[2]!) + ' %.'
  match = /^The enacted budget changes the income tax rate from ([\d.]+)\s*% to ([\d.]+)\s*%\.$/.exec(text)
  if (match) return 'Schválený rozpočet mění sazbu daně z příjmů ze ' + decimal(match[1]!) + ' % na ' + decimal(match[2]!) + ' %.'
  match = /^The connection's monthly care referral capacity fell from ([\d,]+) to ([\d,]+)\.$/.exec(text)
  if (match) return 'Měsíční kapacita spojení pro přepravu pacientů klesla z ' + decimal(match[1]!) + ' na ' + decimal(match[2]!) + '.'
  match = /^An assessment from ([\w-]+) reported heightened tensions with ([\w-]+)\.$/.exec(text)
  if (match) return localTerritory(match[1]!) + ' · Zpravodajské služby hlásí zvýšené napětí ve vztazích se zemí ' + localTerritory(match[2]!) + '.'
  match = /^(\d+) warheads disabled\. (\d+) remain inaccessible to both sides\.$/.exec(text)
  if (match) return 'Znehodnocené hlavice · ' + decimal(match[1]!) + '. Hlavice nedostupné oběma stranám · ' + decimal(match[2]!) + '.'
  match = /^([\d,]+) additional residents arrived along pooled migration routes\.$/.exec(text)
  if (match) return 'Počet nově příchozích obyvatel na souhrnných migračních trasách činí ' + decimal(match[1]!) + '.'
  match = /^Voters filled (\d+) of (\d+) vacant seats\.$/.exec(text)
  if (match) return 'V doplňovacích volbách se podařilo obsadit ' + match[1] + ' z celkového počtu ' + match[2] + ' volných míst.'
  match = /^(\d+) seats renewed · (.+)$/.exec(text)
  if (match) return 'Počet obnovených mandátů · ' + match[1] + ' · ' + t(match[2]!)
  match = /^(.+) · (\d+\/\d+) (seats|council support)$/.exec(text)
  if (match) return t(match[1]!) + ' · ' + (match[3] === 'seats' ? 'mandáty' : 'podpora rady') + ' ' + match[2]
  match = /^The chamber nominated (\d+) members for the popular vote\.$/.exec(text)
  if (match) return 'Počet poslanců navržených do přímé volby prezidenta · ' + match[1]
  match = /^Results recorded for (\d+) regions?\.$/.exec(text)
  if (match) return 'Počet regionů se zaznamenanými výsledky · ' + match[1]
  match = /^Contracted deliveries were reduced by ([\d.]+)\s*% through (\d{2} [A-Z][a-z]{2} \d{4})\.$/.exec(text)
  if (match) {
    const end = Date.parse(match[2] + ' UTC')
    if (Number.isFinite(end)) return 'Smluvní dodávky byly sníženy o ' + decimal(match[1]!) + ' % do ' + date.format(end) + ' včetně.'
  }
  match = /^Available energy covered ([\d.]+)\s*% of industrial demand\. Employment changed by ([-+\d.]+) percentage points\.$/.exec(text)
  if (match) return 'Dostupná energie pokryla ' + decimal(match[1]!) + ' % poptávky průmyslu. Změna zaměstnanosti činila ' + decimal(match[2]!) + ' p. b.'
  match = /^The monthly budget includes ([\d.]+) million (\w+) in regional transfers tied to the energy shortage\. Government support is ([\d.]+)%\.$/.exec(text)
  if (match) return 'Měsíční rozpočet zahrnuje ' + decimal(match[1]!) + ' mil. ' + match[2] + ' na transfery regionům kvůli nedostatku energie. Podpora vlády je ' + decimal(match[3]!) + ' %.'
  match = /^Imports and reserves covered ([\d.]+)\s*% of industrial input needs\.$/.exec(text)
  if (match) return 'Dovoz a zásoby pokryly ' + decimal(match[1]!) + ' % potřeby průmyslových vstupů.'
  match = /^Purchases covered ([\d.]+)\s*% of food demand after imports\.$/.exec(text)
  if (match) return 'Po započtení dovozu pokryly nákupy ' + decimal(match[1]!) + ' % poptávky po jídle.'
  match = /^The harvest was ([\d.]+)\s*% below normal\. Domestic food demand had priority over exports\.$/.exec(text)
  if (match) return 'Sklizeň byla o ' + decimal(match[1]!) + ' % nižší než obvykle. Domácí poptávka po jídle dostala přednost před vývozem.'
  match = /^The model applies a ([\d.]+)\s*% harvest reduction\.$/.exec(text)
  if (match) return 'Model počítá s poklesem sklizně o ' + decimal(match[1]!) + ' %.'
  match = /^Consultations offered after reviewing the political cost of escalation \(([\d,]+) \/ ([\d,]+)\)$/.exec(text)
  if (match) return 'Po vyhodnocení politických nákladů eskalace byla nabídnuta jednání (' + decimal(match[1]!) + ' / ' + decimal(match[2]!) + ')'
  match = /^International assistance funded ([\d,]+) treatments\.$/.exec(text)
  if (match) return 'Z mezinárodní pomoci se podařilo uhradit ' + decimal(match[1]!) + ' ošetření.'
  match = /^(.+) · (Negotiations|Signed|Ratified|In force|Suspended|Withdrawn|Acceded) \(simulated decision\)\.$/.exec(text)
  if (match && t(match[1]!) !== match[1]) return t(match[1]!) + ' · ' + agreementStatus(match[2]!) + ' (rozhodnutí v simulaci).'
  return text
}
