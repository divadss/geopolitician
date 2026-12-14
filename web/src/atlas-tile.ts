import type { GeoJSONVT } from '@maplibre/geojson-vt'
import { fromGeojsonVt } from '@maplibre/vt-pbf'

// The first regional zoom is prebuilt. Deeper zooms use the same layer
// names and encoding on demand in the worker.
export const detailZoom = 5
export function encodeTile(sources: Record<string, GeoJSONVT>, z: number, x: number, y: number) {
  const layers: Parameters<typeof fromGeojsonVt>[0] = {}
  for (const [name, source] of Object.entries(sources)) {
    const tile = source.getTile(z, x, y)
    if (tile?.features.length) layers[name] = tile
  }
  return Object.keys(layers).length ? fromGeojsonVt(layers, { version: 2, extent: 8192 }) : new Uint8Array()
}
