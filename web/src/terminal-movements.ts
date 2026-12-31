import type { TerminalMovement, TerminalTraffic } from './api'

// A return link references the current month's records by identity. No stale
// quantities, array offsets or DOM nodes are retained across live updates.
export interface TerminalOrigin {
  terminal:string
  name:string
  connection:string
  search:string
  direction:'in'|'out'|''
  activity:'busy'|'gap'|'idle'|''
  traffic:TerminalTraffic|''
}

type Link = Pick<TerminalMovement,'fromTerminalId'|'toTerminalId'|'traffic'|'requested'|'delivered'> & {
  key:string; movements:TerminalMovement[]
}

// Different supply contracts can use the same terminals. Only add the
// physical quantities. Reasons, restrictions and delays belong to each record.
export function terminalLinks(movements:TerminalMovement[]) {
  const links = new Map<string,Link>()
  for (const movement of movements) {
    const { traffic, fromTerminalId, toTerminalId, requested, delivered } = movement
    const key = JSON.stringify([traffic, fromTerminalId, toTerminalId])
    const link = links.get(key)
    if (!link) {
      links.set(key, { key, traffic, fromTerminalId, toTerminalId, requested, delivered, movements:[movement] })
    } else {
      link.requested += requested
      link.delivered += delivered
      link.movements.push(movement)
    }
  }
  return [...links.values()]
}
