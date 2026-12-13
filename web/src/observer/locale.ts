import { prefs } from './preferences'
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

export function t(text:string) {
  if (prefs.language !== 'cs') return text
  const key = text.replace(/\s+/g,' ')
  return Object.hasOwn(labels.value,key) ? labels.value[key]! : text
}
