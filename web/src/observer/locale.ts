import { prefs } from './preferences'
import labels from './cs.json'
export function t(text:string) {
  if (prefs.language !== 'cs') return text
  const key = text.replace(/\s+/g,' ')
  return Object.hasOwn(labels,key) ? (labels as Record<string,string>)[key]! : text
}
