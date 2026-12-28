import { shallowRef } from 'vue'
import type { World } from './api'
import { numberFormat, language } from './format'
// All panels follow the selected snapshot, including navigation back through the archive.
export const currencyUnits = shallowRef<NonNullable<World['currencyUnits']>>({})
const number = numberFormat({ maximumFractionDigits: 2 })
const smallNumber = numberFormat({ maximumSignificantDigits: 2 })

function amount(value: number, currency: string, units: 'millions' | 'units') {
  const inMillions = units === 'millions' && (value === 0 || Math.abs(value) >= 0.01)
  const displayed = units === 'millions' && !inMillions ? value * 1_000_000 : value
  const formatter = displayed !== 0 && Math.abs(displayed) < 0.01 ? smallNumber : number
  if (language.value === 'cs') return formatter.format(displayed) + (inMillions ? ' mil. ' : ' ') + (currency === 'CZK' ? 'Kč' : currency)
  return formatter.format(displayed) + (inMillions ? 'm ' : ' ') + currency
}

// The snapshot stores millions of the original units. Apply redenomination
// before choosing a display magnitude and retain precision for small economies.
export function shortMoney(value: number, currency: string) {
  const display = currencyUnits.value[currency]
  const local = value / (display?.divisor ?? 1)
  const code = display?.code ?? currency
  if (Math.abs(local) < 1000) return amount(local, code, 'millions')
  const cs = language.value === 'cs'
  const trillion = Math.abs(local) >= 1e6
  const unit = trillion ? (cs ? ' bil. ' : 'T ') : (cs ? ' mld. ' : 'B ')
  return number.format(local / (trillion ? 1e6 : 1000)) + unit + (cs && code === 'CZK' ? 'Kč' : code)
}

export function localUnits(value: number, currency: string) {
  const display = currencyUnits.value[currency]
  return amount(value / (display?.divisor ?? 1), display?.code ?? currency, 'units')
}

export function formatMoney(value: number, currency: string, unitsPerDollar: number, units: 'millions' | 'units' = 'millions') {
  const display = currencyUnits.value[currency]
  const local = amount(value / (display?.divisor ?? 1), display?.code ?? currency, units)
  return currency === 'USD' ? local : local + ' (' + amount(value / unitsPerDollar, 'USD', units) + ')'
}
