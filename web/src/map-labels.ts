import type { Map as MapLibreMap } from 'maplibre-gl'

// MapLibre decides which text to draw. DOM markers are outside that collision
// system, so read the visible labels once per view, not once per candidate.
export function visibleNames(view: MapLibreMap, localPlace: (name: string) => string) {
  // Country lettering is a background layer and never displaces a marker.
  const layers = ['region-labels', 'territory-labels', 'places']
  const zoom = view.getZoom()
  const bearing = view.getBearing()
  const center = view.getCenter().lng
  const bounds: { x: number; y: number; w: number; h: number; c: number; s: number }[] = []
  for (const { layer, geometry, properties } of view.queryRenderedFeatures({ layers })) {
    if (geometry.type !== 'Point') continue
    const [lon, lat] = geometry.coordinates
    if (lon === undefined || lat === undefined) continue
    // Match the world copy chosen for the markers when panning through 180°.
    const { x, y } = view.project([lon + 360 * Math.round((center - lon) / 360), lat])
    if (layer.id === 'places') {
      // The city dot is fixed, but MapLibre can put the name on any side.
      const size = zoom < 7 ? 10 + Math.max(0, zoom - 2) * .6 : Math.min(16, 13 + (zoom - 7) * .75)
      const width = size * (.54 * localPlace(properties.name).length + .65)
      bounds.push({ x, y, w: width, h: size * .65, c: 1, s: 0 },
        { x, y, w: width / 2, h: size * 1.65, c: 1, s: 0 })
      continue
    }
    const lines = String(properties.text).split('\n')
    const limit = 32
    const fitted = properties.size * 2 ** zoom
    const size = Math.min(limit, fitted)
    const tracking = Math.min(.34, Math.max(0, .32 * (fitted / limit - 1)))
    const width = Math.max(...lines.map(line => line.length)) * size * (.62 + tracking)
    const angle = ((properties.angle ?? 0) - bearing) * Math.PI / 180
    bounds.push({ x, y, w: width / 2 + 2, h: lines.length * size * .56 + 2, c: Math.cos(angle), s: Math.sin(angle) })
  }
  return (x: number, y: number, w: number, h: number) => bounds.some(p => {
    const dx = x - p.x, dy = y - p.y
    const c = Math.abs(p.c), s = Math.abs(p.s)
    return Math.abs(dx) < w + p.w * c + p.h * s && Math.abs(dy) < h + p.h * c + p.w * s &&
      Math.abs(dx * p.c + dy * p.s) < p.w + w * c + h * s &&
      Math.abs(dy * p.c - dx * p.s) < p.h + w * s + h * c
  })
}
