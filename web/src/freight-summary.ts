import type { FreightKind, FreightView, PipeKind, StockCover, StockMovement } from './api'
import type { Theme } from './observer/atlas'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { numberFormat } from './format'

export type FreightFilter = FreightKind | 'all' | 'direct' | 'foodLand' | PipeKind
export function reserveKind(kind: FreightFilter) {
  if (kind === 'foodLand') return 'food'
  if (kind === 'gasLine') return 'lng'
  if (kind === 'oilLine') return 'oil'
  return kind === 'direct' ? 'industry' : kind
}
export function reserveLabel(kind: FreightFilter) {
  const product = reserveKind(kind)
  if (product === 'lng') return 'Natural gas'
  if (product === 'energy' || product === 'all') return 'Industrial inputs'
  return cargoNames[product]
}
export const cargoNames: Record<FreightFilter, string> = {
  all: 'All sea cargo', industry: 'Industrial inputs', direct: 'Inland deliveries', food: 'Food', foodLand: 'Food by land',
  oil: 'Crude oil', oilLine: 'Oil pipelines', lng: 'LNG', gasLine: 'Gas pipelines', coal: 'Coal', products: 'Refined products', energy: 'Energy',
}
export const reserveColors = ['#aa4334', '#d68544', '#e3c782', '#8ebba6', '#40877e']
// The thresholds are stable across years and selections. Harvests span
// seasons, whereas manufacturers reorder components within weeks.
export function coverBounds(filter: FreightFilter) {
  const kind = reserveKind(filter)
  if (kind === 'food') return [30, 60, 120, 240]
  if (kind === 'oil' || kind === 'coal' || kind === 'lng') return [14, 30, 45, 60]
  if (kind === 'products') return [7, 14, 21, 30]
  return [3, 7, 14, 21]
}
export function coverLabels(kind: FreightFilter) {
  const limits = coverBounds(kind)
  return ['< ' + limits[0], ...limits.slice(1).map((v, i) => limits[i] + '–' + (v - 1)), limits.at(-1) + '+']
}

export function coverFor(r: StockCover, filter: FreightFilter) {
  const kind = reserveKind(filter)
  if (kind === 'all' || kind === 'energy') return null
  return r[kind === 'lng' ? 'gas' : kind]
}

// Transit and reserve drawdown are shown alongside this balance. They
// are not extra inflows into a warehouse when cargo is still under way,
// or when the drawn reserve was already included in opening stock.
export function physicalLedger(m: StockMovement, food: boolean) {
  const rows = [
    { label: 'Opening stock', amount: m.opening, sign: '' },
    { label: food ? 'Harvest' : 'Domestic production', amount: m.production, sign: '+' },
    { label: 'Received this month', amount: m.arrived, sign: '+' },
  ]
  if (m.aidReceived) rows.push({ label: 'Aid received', amount: m.aidReceived, sign: '+' })
  rows.push({ label: 'Dispatched', amount: m.sent, sign: '−' })
  if (m.aidSent) rows.push({ label: 'Aid sent', amount: m.aidSent, sign: '−' })
  if (m.loss) rows.push({ label: 'Storage losses', amount: m.loss, sign: '−' })
  rows.push({ label: 'Consumption', amount: m.used, sign: '−' }, { label: 'Closing stock', amount: m.closing, sign: '' })
  return rows
}

export function coverTheme(report: FreightView | null | undefined, kind: FreightFilter): Theme | undefined {
  if (!report || kind === 'all' || kind === 'energy') return
  const label = t(reserveLabel(kind)) + ' · ' + t('Days of cover')
  const values = new Map<string, number>(), display = new Map<string, string>()
  const format = numberFormat({ maximumFractionDigits: 1 })
  for (const r of report.reserves) {
    const days = coverFor(r, kind)
    if (days == null) continue
    values.set(r.country, days)
    display.set(r.country, format.format(days))
  }
  const theme: Theme = { label, legend: coverLabels(kind), bounds: coverBounds(kind), colors: reserveColors, values, display }
  if (report.country && report.foodDays && reserveKind(kind) === 'food') {
    // At regional scale only the inspected country's warehouses override
    // the national shade. Outside it the tooltip keeps the national figure.
    const regional = { values: new Map(values), display: new Map(display) }
    for (const [region, days] of Object.entries(report.foodDays)) {
      regional.values.set(region, days)
      regional.display.set(region, localTerritory(region) + ' · ' + format.format(days))
    }
    theme.regional = regional
  }
  return theme
}
