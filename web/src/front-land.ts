import type { RouteEndpoint } from './api'
import { mapAsset } from './map-assets'
import { frontRegion, lakeIndex, type Shape } from './map-overlays'

// Reuse the same cached regional files as the tile worker. A feature queried
// from MapLibre itself may end at a tile edge and change when the player pans.
const cells = new Map<string, Promise<Map<string, Shape>>>()
const projected = new WeakMap<Shape, { longitude: number; area: Shape }>()
let water: Promise<ReturnType<typeof lakeIndex>> | undefined

async function features(path: string): Promise<Shape[]> {
  const response = await fetch(mapAsset(path))
  if (!response.ok) throw Error('Map geometry unavailable')
  return (await response.json()).features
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

export async function frontLand(at: RouteEndpoint, tiled: boolean, fiction: boolean): Promise<Shape | undefined> {
  const fallback = (fiction ? 'fiction/' : '') + 'regions.geojson'
  if (!fiction) {
    water ??= Promise.all(['lakes.geojson', 'regional-lakes.geojson'].map(features))
      .then(rows => lakeIndex(rows.flat()))
      .catch(error => { water = undefined; throw error })
  }
  const detail = tiled ? regions(detailPath(at)).catch(() => undefined) : undefined
  const [cell, lakes] = await Promise.all([detail, fiction ? [] : water!])
  const index = cell?.has(at.id) ? cell : await regions(fallback)
  const region = index.get(at.id)
  if (!region) return
  // The jump-to-front preview and the settled view need exactly the
  // same coast. Its lifetime follows the bounded source cell cache.
  const cached = projected.get(region)
  if (cached?.longitude === at.longitude) return cached.area
  const area = frontRegion(region, at.longitude, lakes, index)
  projected.set(region, { longitude: at.longitude, area })
  return area
}
