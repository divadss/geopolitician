const number = new Intl.NumberFormat('en', { maximumFractionDigits: 2 })
const smallNumber = new Intl.NumberFormat('en', { maximumSignificantDigits: 2 })

function amount(value: number, currency: string, units: 'millions' | 'units') {
  const inMillions = units === 'millions' && (value === 0 || Math.abs(value) >= 0.01)
  const displayed = units === 'millions' && !inMillions ? value * 1_000_000 : value
  const formatter = displayed !== 0 && Math.abs(displayed) < 0.01 ? smallNumber : number
  return formatter.format(displayed) + (inMillions ? 'm ' : ' ') + currency
}

export function formatMoney(value: number, currency: string, unitsPerDollar: number, units: 'millions' | 'units' = 'millions') {
  const local = amount(value, currency, units)
  return currency === 'USD' ? local : local + ' (' + amount(value / unitsPerDollar, 'USD', units) + ')'
}
