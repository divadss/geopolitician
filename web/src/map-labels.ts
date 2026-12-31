import { ScreenIndex } from './screen-index'
import type { Map as MapLibreMap } from 'maplibre-gl'

// Shared with the MapLibre style. Top and bottom anchor offsets are measured in em.
export const labelLineHeight = 1.18
export const labelInset = { country:.44, region:.12 }

// MapLibre decides which text to draw. DOM markers are outside that collision
// system, so read the visible labels once per view, not once per candidate.
export function visibleNames(view: MapLibreMap, localPlace: (name: string) => string) {
  const layers = ['country-labels', 'sovereign-labels', 'region-labels', 'territory-labels', 'places']
  const zoom = view.getZoom()
  const bearing = view.getBearing()
  const center = view.getCenter().lng
  type Label = { x: number; y: number; w: number; h: number; c: number; s: number }
  const bounds = new ScreenIndex<Label>()
  function add(p: Label) {
    bounds.add(p, p.w * Math.abs(p.c) + p.h * Math.abs(p.s), p.h * Math.abs(p.c) + p.w * Math.abs(p.s))
  }
  for (const { layer, geometry, properties } of view.queryRenderedFeatures({ layers })) {
    if (geometry.type !== 'Point') continue
    const [lon, lat] = geometry.coordinates
    if (lon === undefined || lat === undefined) continue
    // Match the world copy chosen for the markers when panning through 180°.
    const { x, y } = view.project([lon + 360 * Math.round((center - lon) / 360), lat])
    if (layer.id === 'places') {
      // The city dot is fixed, but MapLibre can put the name on any side.
      const base = properties.rank <= 3 ? 12 : 10
      const size = zoom < 7 ? base + Math.max(0, zoom - 2) * .6 : base + 3 + (13 - base) * Math.min(1, (zoom - 7) / 4)
      const width = size * (.54 * localPlace(properties.name).length + .65)
      add({ x, y, w: width, h: size * .65, c: 1, s: 0 })
      add({ x, y, w: width / 2, h: size * 1.65, c: 1, s: 0 })
      continue
    }
    const lines = String(properties.text).split('\n')
    const national = layer.id === 'country-labels' || layer.id === 'sovereign-labels'
    const limit = national ? 46 : 29
    const fitted = properties.size * 2 ** zoom
    const size = Math.min(limit, fitted)
    const tracking = Math.min(.34, Math.max(0, .32 * (fitted / limit - 1)))
    const width = Math.max(...lines.map(line => line.length)) * size * ((national ? .845 : .605) + tracking)
    const angle = ((properties.angle ?? 0) - bearing) * Math.PI / 180
    const inset = national ? labelInset.country : labelInset.region
    const halo = .65 + Math.min(1,Math.max(0,zoom / 6)) * (national ? .7 : .35) + .35
    const h = size * (lines.length * labelLineHeight - inset) + halo
    add({ x, y, w: width / 2 + 2, h, c: Math.cos(angle), s: Math.sin(angle) })
  }
  return (x: number, y: number, w: number, h: number) => bounds.some(x, y, w, h, p => {
    const dx = x - p.x, dy = y - p.y
    const c = Math.abs(p.c), s = Math.abs(p.s)
    return Math.abs(dx) < w + p.w * c + p.h * s && Math.abs(dy) < h + p.h * c + p.w * s &&
      Math.abs(dx * p.c + dy * p.s) < p.w + w * c + h * s &&
      Math.abs(dy * p.c - dx * p.s) < p.h + w * s + h * c
  })
}
