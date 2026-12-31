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

function groupByYear(series:EconomicSample[],included?:Set<string>) {
  const years = new Map<string,EconomicSample[]>()
  for (const p of series) {
    if (included && !included.has(p.month.slice(5,7))) continue
    const year = p.month.slice(0,4)
    const group = years.get(year)
    if (group) group.push(p)
    else years.set(year,[p])
  }
  return years
}

// When the most recent year is incomplete, allow the chart and its readout to
// use the same calendar months in each year. Omit years missing a required month.
export function matchingMonths(series:EconomicSample[]) {
  const end = series.at(-1)?.month.slice(0,4)
  if (!end || series[0]?.month.startsWith(end)) return
  const included = new Set(series.filter(p => p.month.startsWith(end)).map(p => p.month.slice(5,7)))
  if (included.size >= 12) return
  const matched = groupByYear(series,included)
  const years = [...matched.values()].filter(group => group.length === included.size)
  if (years.length > 1) return { series:years.flat(), months:[...included] }
}

export function economicSeries(series:EconomicSample[], annual:boolean):Observation[] {
  if (!annual) return series.map((p,i) => {
    const last = series[i-1]
    return { value:p, previous:last?.month.slice(0,7) === previousMonth(p.month) ? last : undefined,
      months:1, through:p.month.slice(0,7) }
  })
  const years = groupByYear(series)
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
