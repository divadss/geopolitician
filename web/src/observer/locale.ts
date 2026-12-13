import { prefs } from './preferences'
import labels from './cs.json'

export function creditUnit(amount: number) {
  if (prefs.language === 'cs') return amount === 1 ? 'kredit' : amount >= 2 && amount <= 4 ? 'kredity' : 'kreditů'
  return amount === 1 ? 'credit' : 'credits'
}

export function t(text:string) {
  if (prefs.language !== 'cs') return text
  const key = text.replace(/\s+/g,' ')
  return Object.hasOwn(labels,key) ? (labels as Record<string,string>)[key]! : text
}
