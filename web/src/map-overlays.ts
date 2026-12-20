import type { FeatureCollection, Geometry, Position } from 'geojson'
import type { MilitaryMarker } from './api'

type Coordinate = { x: number; y: number }
type Group = Coordinate & { members: MilitaryMarker[] }

// Keep the anchor of the largest formation. An average may put the badge
// offshore or on the other side of a border. Do not mix totals and units.
export function groupArmies(rows: MilitaryMarker[], project: (row: MilitaryMarker) => Coordinate, distance: number) {
  const groups: Group[] = []
  for (const row of rows) {
    const { x, y } = project(row)
    const group = groups.find(p => Math.abs(p.x - x) <= distance && Math.abs(p.y - y) <= distance * .7)
    if (group) group.members.push(row)
    else groups.push({ x, y, members: [row] })
  }
  return groups
}

export function intensity(volume: number, highest: number) {
  if (!(volume > 0) || !(highest > 0)) return 0
  return Math.sqrt(Math.min(1, volume / highest))
}

// Use actual shared segments in the visible vector tiles. A coastline,
// tile cut or boundary between two holdings of one side is not a front.
type Zone = { regionId: string; sovereign: string; controller: string }
type Shape = { properties: { id?: string }; geometry: Geometry }
export function contactLines(areas: Shape[], zones: Zone[], owner: (id: string) => string | undefined): FeatureCollection {
  const held = new Map(zones.map(z => [z.regionId, z]))
  const borders = new Map<string, { zone: Zone; line: Position[] }>()
  const lines: Position[][] = []
  function scan(area: Shape, add: boolean) {
    const id = area.properties.id
    if (!id) return
    const zone = held.get(id)
    if (add && !zone) return
    const ruler = zone?.controller ?? owner(id)
    if (!ruler) return
    const geometry = area.geometry
    const rings = geometry.type === 'Polygon' ? geometry.coordinates :
      geometry.type === 'MultiPolygon' ? geometry.coordinates.flat() : []
    for (const ring of rings) {
      let a = ''
      for (let i = 0; i < ring.length; i++) {
        const p = ring[i]!
        const b = Math.round(p[0]! * 1e6) + ',' + Math.round(p[1]! * 1e6)
        if (a && a !== b) {
          const key = a < b ? a + '/' + b : b + '/' + a
          if (add && zone) borders.set(key, { zone, line: [ring[i - 1]!, p] })
          else {
            const edge = borders.get(key)
            if (edge && edge.zone.regionId !== id && edge.zone.sovereign === ruler && edge.zone.controller !== ruler) {
              lines.push(edge.line)
              borders.delete(key)
            }
          }
        }
        a = b
      }
    }
  }
  for (const area of areas) scan(area, true)
  if (borders.size) for (const area of areas) scan(area, false)
  return { type: 'FeatureCollection', features: lines.length
    ? [{ type: 'Feature', properties: {}, geometry: { type: 'MultiLineString', coordinates: lines } }] : [] }
}
