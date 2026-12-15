import type { CivilTerminal, HistoricalTransportSite } from './api'

declare const __PORT_ANCHORS__: Record<string, [number, number]>
const ports = __PORT_ANCHORS__
declare const __INLAND_EXITS__: Record<string, { longitude: number; latitude: number }>
export const inlandExits = __INLAND_EXITS__

export function portPoint<T extends { longitude: number; latitude: number }>(point: T, id: string) {
  const coordinates = ports[id]
  return coordinates && { ...point, longitude: coordinates[0], latitude: coordinates[1] }
}

export function terminalPosition(terminal: CivilTerminal) {
  if (terminal.mode !== 'port') return terminal
  return portPoint(terminal, terminal.id) ?? portPoint(terminal, terminal.regionId)
}

export function sitePosition(site: HistoricalTransportSite) {
  return site.kind === 'port' ? portPoint(site, site.id) ?? site : site
}
