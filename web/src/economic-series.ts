import type { EconomicSample } from './api'

export type Observation = {
  value:EconomicSample
  previous?:EconomicSample
  months:number
  through:string
}

function previousMonth(month:string) {
  const m = Number(month.slice(5,7))
  return m > 1 ? month.slice(0,5) + String(m-1).padStart(2,'0') : (Number(month.slice(0,4))-1) + '-12'
}

// In a yearly report production, income and trade are flows. A price index
// and a reserve balance are observations at the end of the last available month.
function yearTotal(year:string, months:EconomicSample[]) {
  const total = { ...months[0]!, month:year }
  for (let i=1; i<months.length; i++) {
    const p = months[i]!
    total.output += p.output
    total.income += p.income
    total.importsUsd += p.importsUsd
    total.exportsUsd += p.exportsUsd
    total.reservesUsd = p.reservesUsd
    total.price = p.price
  }
  return total
}

export function economicSeries(series:EconomicSample[], annual:boolean):Observation[] {
  if (!annual) return series.map((p,i) => {
    const last = series[i-1]
    return { value:p, previous:last?.month.slice(0,7) === previousMonth(p.month) ? last : undefined,
      months:1, through:p.month.slice(0,7) }
  })
  const years = new Map<string,EconomicSample[]>()
  for (const p of series) {
    const year = p.month.slice(0,4)
    const group = years.get(year)
    if (group) group.push(p)
    else years.set(year,[p])
  }
  return Array.from(years, ([year, months]) => {
    const prior = String(Number(year)-1)
    // A year in progress must never be compared with the whole previous year.
    // Match the exact months even if the scenario began partway through a year.
    const included = new Set(months.map(m => m.month.slice(5,7)))
    const comparable = years.get(prior)?.filter(m => included.has(m.month.slice(5,7)))
    return { value:yearTotal(year,months), months:months.length, through:months.at(-1)!.month.slice(0,7),
      previous:comparable?.length === months.length ? yearTotal(prior,comparable) : undefined }
  })
}
