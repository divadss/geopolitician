import { dateFormat } from '../format'
import { prefs } from './preferences'
import { countryPair } from './place-names'
import { shallowRef, watch } from 'vue'

const labels = shallowRef<Record<string, string>>({})
let loading: Promise<void> | undefined
export function loadLanguage() {
  if (prefs.language !== 'cs') return
  return loading ??= import('./cs.json').then(module => { labels.value = module.default })
    .catch(() => { loading = undefined })
}
watch(() => prefs.language, loadLanguage)

export function creditUnit(amount: number) {
  if (prefs.language === 'cs') return amount === 1 ? 'kredit' : amount >= 2 && amount <= 4 ? 'kredity' : 'kreditů'
  return amount === 1 ? 'credit' : 'credits'
}

const calendar = dateFormat({ day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC' })

export function t(text:string): string {
  if (prefs.language !== 'cs') return text
  if (text.length === 10 && /^\d{4}-\d{2}-\d{2}$/.test(text)) {
    const day = Date.parse(text + 'T00:00:00Z')
    if (Number.isFinite(day)) return calendar.format(day)
  }
  const key = text.replace(/\s+/g,' ')
  if (Object.hasOwn(labels.value,key)) return labels.value[key]!
  const rescue = /^(.+) · (\d+) dead, (\d+) injured, (\d+) evacuated\.$/.exec(key)
  if (rescue) return rescue[1] + ' · oběti ' + rescue[2] + ', zranění ' + rescue[3] + ', evakuovaní ' + rescue[4] + '.'
  // Translate only the movement's generated label. Its local name can contain a player's country name.
  const party = /^(Reform group|Regional front|Independence league|Integrity alliance|People’s voice|New path|Labour alliance|Liberal union|Green future|Traditional union|Libertarian|Anarcho-capitalist) · (.+ \d{1,4})$/.exec(text)
  if (party) return t(party[1]!) + ' · ' + party[2]!
  const negotiation = /^(Energy security|Industrial supplies|Food security|Development finance|Technology exchange) · (Proposal|Counteroffer|In force|Declined|Completed|Incomplete|Repudiation|Suspended)$/.exec(key)
  if (negotiation) {
    const stage = negotiation[2] === 'In force' ? 'V platnosti' : negotiation[2] === 'Completed' ? 'Splněno' : t(negotiation[2]!)
    return t(negotiation[1]!) + ' · ' + stage
  }
  const agreement = 'Arms limitation · '
  if (key.startsWith(agreement)) {
    const parties = countryPair(key.slice(agreement.length))
    if (parties) return 'Omezení výzbroje · ' + parties.join(' a ')
  }
  return text
}
