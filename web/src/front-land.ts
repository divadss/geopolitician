import type { Geometry, Position } from 'geojson'
import type { RouteEndpoint } from './api'
import { mapAsset } from './map-assets'
import { polygons, type Shape } from './map-overlays'

// Reuse the same cached regional files as the tile worker. A feature queried
// from MapLibre itself may end at a tile edge and change when the player pans.
const cells = new Map<string, Promise<Map<string, Shape>>>()
let water: Promise<ReturnType<typeof lakeBounds>[]> | undefined

async function features(path: string): Promise<Shape[]> {
  const response = await fetch(mapAsset(path))
  if (!response.ok) throw Error('Map geometry unavailable')
  return (await response.json()).features
}

function lakeBounds(rings: Position[][]) {
  let west = Infinity, south = Infinity, east = -Infinity, north = -Infinity
  for (const point of rings[0] ?? []) {
    west = Math.min(west, point[0]!)
    east = Math.max(east, point[0]!)
    south = Math.min(south, point[1]!)
    north = Math.max(north, point[1]!)
  }
  return { rings, west, south, east, north }
}

function regions(path: string) {
  const cell = cells.get(path) ?? features(path).then(rows => {
    const index = new Map<string, Shape>()
    for (const row of rows) if (row.properties.id) index.set(row.properties.id, row)
    return index
  }).catch(error => { cells.delete(path); throw error })
  cells.delete(path)
  cells.set(path, cell)
  if (cells.size > 3) cells.delete(cells.keys().next().value!)
  return cell
}

function detailPath({ longitude, latitude }: RouteEndpoint) {
  const x = Math.floor((longitude + 180) / 45) % 8
  const y = Math.floor((1 - Math.asinh(Math.tan(latitude * Math.PI / 180)) / Math.PI) * 4)
  return 'tiles/regions/detail-' + x + '-' + Math.max(0, Math.min(7, y)) + '.json'
}

function wrap(rings: Position[][], centre: number) {
  return rings.map(ring => ring.map(([x, y]) => [x! + 360 * Math.round((centre - x!) / 360), y!]))
}

export async function frontLand(at: RouteEndpoint, tiled: boolean, fiction: boolean): Promise<Shape | undefined> {
  const fallback = (fiction ? 'fiction/' : '') + 'regions.geojson'
  if (!fiction) {
    water ??= Promise.all(['lakes.geojson', 'regional-lakes.geojson'].map(features))
      .then(rows => rows.flat().flatMap(row => polygons(row.geometry).map(lakeBounds)))
      .catch(error => { water = undefined; throw error })
  }
  const detail = tiled ? regions(detailPath(at)).catch(() => undefined) : undefined
  const [cell, lakes] = await Promise.all([detail, fiction ? [] : water!])
  const region = cell?.get(at.id) ?? (await regions(fallback)).get(at.id)
  if (!region) return
  const land = polygons(region.geometry).map(poly => lakeBounds(wrap(poly, at.longitude)))
  const geometry: Geometry = { type: 'MultiPolygon', coordinates: land.map(p => p.rings) }
  const nearby: Position[][][] = []
  for (const lake of lakes) {
    const shift = 360 * Math.round((at.longitude - (lake.west + lake.east) / 2) / 360)
    if (land.some(p => p.west <= lake.east + shift && lake.west + shift <= p.east &&
        p.south <= lake.north && lake.south <= p.north))
      nearby.push(shift ? wrap(lake.rings, at.longitude) : lake.rings)
  }
  return { properties: region.properties, geometry, water: nearby }
}
