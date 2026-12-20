import type { RouteSource } from './map-routes'
import type { FeatureCollection, Point } from 'geojson'
import type { GeoJSONSource, LayerSpecification, Map as MapLibreMap } from 'maplibre-gl'
import { infrastructureIcon, siteSize } from './infrastructure-icons'

export type Badge = {
  kind: 'terminal' | 'passenger' | 'trade'
  id: string; name: string; title: string
  regionId?: string
} & ({ site: 'airport' | 'port'; restricted: boolean } | { symbol: string })

export const badgeLayers = ['traffic-badges', 'terminal-badges'] as const
export type BadgeLayer = typeof badgeLayers[number]

export const symbols: LayerSpecification[] = badgeLayers.map(id => ({
  id, type: 'symbol', source: id,
  layout: {
    visibility: 'none',
    'icon-image': ['get', 'icon'], 'icon-padding': 1,
    'icon-size': id === 'terminal-badges' ? siteSize : 1,
    'icon-allow-overlap': id === 'traffic-badges' ? ['step', ['zoom'], false, 4, true] : false,
    'icon-ignore-placement': id === 'traffic-badges',
  },
}))

// Use the original screen-space spacing at any zoom. Only immediate neighbors
// can intersect, even with dense traffic.
export class Spacing {
  private cells = new Map<number, { x: number; y: number }>()
  constructor(private width: number, private height: number) {}
  take(x: number, y: number) {
    const key = Math.floor(y / this.height) * 65536 + Math.floor(x / this.width)
    for (let dy = -65536; dy <= 65536; dy += 65536) {
      for (let dx = -1; dx <= 1; dx++) {
        const p = this.cells.get(key + dy + dx)
        if (p && Math.abs(p.x - x) < this.width && Math.abs(p.y - y) < this.height) return false
      }
    }
    this.cells.set(key, { x, y })
    return true
  }
}

function icon(view: MapLibreMap, item: Badge) {
  const key = item.kind + '-' + ('site' in item ? (item.restricted ? 'restricted-' : '') + item.site : item.symbol)
  if (view.hasImage(key)) return key
  // Food shipments also link to a terminal but remain moving traffic badges.
  if ('site' in item) {
    const site = infrastructureIcon(item.site, 'civil', item.restricted)
    view.addImage(key, site.getContext('2d')!.getImageData(0, 0, site.width, site.height), { pixelRatio: 2 })
    return key
  }
  const canvas = document.createElement('canvas')
  const h = item.kind === 'terminal' ? 26 : 22
  const w = item.symbol.endsWith('%') ? 42 : h
  canvas.width = w * 2
  canvas.height = h * 2
  const ctx = canvas.getContext('2d')!
  ctx.scale(2, 2)
  ctx.fillStyle = item.kind === 'terminal' ? '#193228' : item.kind === 'trade' ? '#24292c' : '#192b3a'
  ctx.strokeStyle = item.kind === 'terminal' ? '#b6efbf' :
    item.kind === 'trade' ? '#e5c27e' : '#a7dbff'
  ctx.beginPath()
  ctx.roundRect(.5, .5, w - 1, h - 1, item.kind === 'passenger' ? 4 : h / 2)
  ctx.fill()
  ctx.stroke()
  ctx.fillStyle = ctx.strokeStyle
  ctx.font = w > h ? 'bold 12px Arial' : '15px "Segoe UI Symbol", sans-serif'
  ctx.textAlign = 'center'
  ctx.textBaseline = 'middle'
  ctx.fillText(item.symbol, w / 2, h / 2, w - 3)
  view.addImage(key, ctx.getImageData(0, 0, canvas.width, canvas.height), { pixelRatio: 2 })
  return key
}

export function badgeBatch(view: MapLibreMap, layer: BadgeLayer, points?: RouteSource) {
  const data: FeatureCollection<Point> = { type: 'FeatureCollection', features: [] }
  return {
    add(item: Badge, lng: number, lat: number, route = '') {
      const properties = { kind: item.kind, id: item.id, name: item.name, title: item.title,
        regionId: item.regionId, icon: icon(view, item) }
      if (points) points.put(item.kind + '/' + item.id + '/' + route, { longitude: lng, latitude: lat }, undefined, properties)
      else data.features.push({ type: 'Feature', geometry: { type: 'Point', coordinates: [lng, lat] }, properties })
    },
    publish() {
      // An empty but visible GeoJSON source still schedules tile work on every pan.
      const visibility = (points?.size ?? data.features.length) ? 'visible' : 'none'
      if (view.getLayoutProperty(layer, 'visibility') !== visibility) view.setLayoutProperty(layer, 'visibility', visibility)
      const source = view.getSource<GeoJSONSource>(layer)!
      if (points) points.publish(source)
      else source.setData(data)
    },
  }
}
