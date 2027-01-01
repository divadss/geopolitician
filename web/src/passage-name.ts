import { numberFormat } from './format'
import { t } from './observer/locale'

const straits = new Set(['Taiwan', 'Korea', 'Dover', 'Bering', 'Makassar', 'Lombok', 'Torres', 'Magellan'])
export function passageName(id: string) {
  if (id === 'Panama' || id === 'Kiel') return t(id + ' Canal')
  return t(straits.has(id) ? id + ' Strait' : id)
}

const tonnes = numberFormat({ maximumFractionDigits: 0 }).format
export function passageCargo(units: number) {
  return tonnes(units * 20_000) + ' t'
}
