import type { FeatureCollection, Point } from 'geojson'
import type { GeoJSONSource, LayerSpecification, Map as MapLibreMap } from 'maplibre-gl'

export type Badge = {
  kind: 'terminal' | 'passenger' | 'trade' | 'flag'
  id: string; name: string; title: string; symbol: string
  regionId?: string; restricted?: boolean
}

export const badgeLayers = ['traffic-badges', 'terminal-badges', 'flag-badges'] as const
export type BadgeLayer = typeof badgeLayers[number]

export const symbols: LayerSpecification[] = badgeLayers.map(id => ({
  id, type: 'symbol', source: id,
  layout: {
    visibility: 'none',
    'icon-image': ['get', 'icon'], 'icon-padding': 1,
    'icon-allow-overlap': ['step', ['zoom'], false, 4, true],
    'icon-ignore-placement': id === 'traffic-badges',
    'icon-offset': id === 'flag-badges' ? [0, 21] : [0, 0],
  },
}))

// Use the original screen-space spacing at any zoom. Only immediate neighbors
// can intersect, even on a large display with many regional flags.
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
  if (item.kind === 'flag') return item.symbol
  const key = item.kind + (item.restricted ? '-restricted-' : '-') + item.symbol
  if (view.hasImage(key)) return key
  const canvas = document.createElement('canvas')
  const h = item.kind === 'terminal' ? 26 : 22
  const w = item.symbol.endsWith('%') ? 42 : h
  canvas.width = w * 2
  canvas.height = h * 2
  const ctx = canvas.getContext('2d')!
  ctx.scale(2, 2)
  ctx.fillStyle = item.kind === 'terminal' ? '#193228' : item.kind === 'trade' ? '#24292c' : '#192b3a'
  ctx.strokeStyle = item.restricted ? '#f7c392' : item.kind === 'terminal' ? '#b6efbf' :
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

export async function addFlag(view: MapLibreMap, key: string, url: string, active: () => boolean) {
  const img = new Image()
  img.src = url.split('#')[0]!
  await img.decode()
  if (!active()) return
  const canvas = document.createElement('canvas')
  canvas.width = 60
  canvas.height = 48
  const ctx = canvas.getContext('2d')!
  ctx.fillStyle = '#192630'
  ctx.strokeStyle = '#c5d2d7'
  ctx.lineWidth = 2
  ctx.beginPath()
  ctx.roundRect(1, 1, 58, 46, 8)
  ctx.fill()
  ctx.stroke()
  ctx.drawImage(img, 6, 6, 48, 36)
  view.addImage(key, ctx.getImageData(0, 0, 60, 48), { pixelRatio: 2 })
}

export function badgeBatch(view: MapLibreMap, layer: BadgeLayer) {
  const data: FeatureCollection<Point> = { type: 'FeatureCollection', features: [] }
  return {
    add(item: Badge, lng: number, lat: number) {
      data.features.push({ type: 'Feature', geometry: { type: 'Point', coordinates: [lng, lat] },
        properties: { kind: item.kind, id: item.id, name: item.name, title: item.title,
          regionId: item.regionId, icon: icon(view, item) } })
    },
    publish() {
      // An empty but visible GeoJSON source still schedules tile work on every pan.
      const visibility = data.features.length ? 'visible' : 'none'
      if (view.getLayoutProperty(layer, 'visibility') !== visibility) view.setLayoutProperty(layer, 'visibility', visibility)
      view.getSource<GeoJSONSource>(layer)?.setData(data)
    },
  }
}
