import type { Invoice, TradeRow } from './commerce'

type Route = Pick<Invoice, 'mode' | 'days' | 'freight'> & { via?: string | null; amount: number | null }

// One invoice includes both goods and services. Only the first 15 product
// lines take up freight space. A seller receives the sum instead of the lines.
export function tradeShipments(bill: Invoice | TradeRow['sale']): Route[] {
  if (!bill || !(bill.freight > 0)) return []
  const { mode, via, days, freight, additional } = bill
  if (!additional) return [{ mode, via, days, freight, amount: null }]
  const cargo = 'goods' in bill ? bill.goods.slice(0, 15).reduce((sum, n) => sum + n, 0) : bill.cargo
  const amount = cargo == null ? null : Math.max(0, cargo - additional.amount)
  return [{ mode, via, days, amount, freight: freight - additional.freight }, additional]
}
