import type { Feature, LineString, MultiLineString, Point } from 'geojson'
import type { GeoJSONFeatureDiff, GeoJSONSource, GeoJSONSourceDiff } from 'maplibre-gl'

type Position = { longitude: number; latitude: number }
type Properties = Record<string, string | number | boolean | undefined>
type Segment = { key: string; entry: Entry }
type JourneyPath = { id: string; style: Properties; segments: Segment[] }
type Entry = { from: Position; to?: Position; properties: Properties }

function sameStyle(a: Properties, b: Properties) {
  for (const key in a) if (a[key] !== b[key] || !Object.hasOwn(b, key)) return false
  for (const key in b) if (!Object.hasOwn(a, key)) return false
  return true
}

function samePoint(a: Position, b: Position) {
  return a.longitude === b.longitude && a.latitude === b.latitude
}

function geometry({ from, to }: Entry): LineString | MultiLineString | Point {
  return to ? routeLine(from, to) : { type: 'Point', coordinates: [from.longitude, from.latitude] }
}

// MapLibre retains the geometry. Only keep the inputs for the last published
// batch here. An unrelated change (e.g. fatigue) never rebuilds the line.
export class RouteSource {
  private current = new Map<string, Entry>()
  private next = new Map<string, Entry>()
  private repeats = new Map<string, number>()
  private paths = new WeakMap<Position[], JourneyPath>()

  put(key: string, from: Position, to: Position | undefined, properties: Properties) {
    this.insert('0:' + key, { from, to, properties })
  }

  private insert(key: string, entry: Entry) {
    // Parallel services between the same endpoints can share the logical key.
    if (this.next.has(key)) {
      const n = (this.repeats.get(key) ?? 0) + 1
      this.repeats.set(key, n)
      key = n + key.slice(1)
    }
    this.next.set(key, entry)
  }

  // Only the current leg depends on the interpolated position. A finished
  // or future leg retains its endpoints, id and cached MapLibre geometry.
  journey(id: string, path: Position[], leg: number, position: Position, style: Properties, destination?: Position) {
    // A movement update keeps its path until a reroute. Reuse feature ids
    // and unchanged entries even when one formation moves on a long route.
    let cached = this.paths.get(path)
    if (!cached || cached.id !== id || !sameStyle(cached.style, style)) {
      cached = { id, style: { ...style }, segments: [] }
      this.paths.set(path, cached)
    }
    const { segments } = cached
    const segment = (index: number, from: Position, to: Position, completed: boolean) => {
      if (samePoint(from, to)) return
      const slot = 2 * index + Number(completed)
      let saved = segments[slot]
      if (!saved || !samePoint(saved.entry.from, from) || !samePoint(saved.entry.to!, to)) {
        const key = saved?.key ?? '0:' + id + '/' + index + '/' + Number(completed)
        const entry = { from, to, properties: { ...style, completed } }
        saved = segments[slot] = { key, entry }
      }
      this.insert(saved.key, saved.entry)
    }
    for (let i = 0; i + 1 < path.length; i++) {
      const end = destination && i === path.length - 2 ? destination : path[i + 1]!
      if (i !== leg) segment(i, path[i]!, end, i < leg)
      else {
        segment(i, path[i]!, position, true)
        segment(i, position, end, false)
      }
    }
  }

  get size() { return this.next.size }

  publish(source: Pick<GeoJSONSource, 'updateData' | 'setData'>) {
    const diff: GeoJSONSourceDiff = {}
    if (this.current.size && this.next.size && !this.hasRetainedGeometry()) {
      // Every geometry moved. Per-feature invalidation would test all the
      // previous and next bounds against every visible tile for no benefit.
      const features: Feature[] = []
      for (const [id, entry] of this.next)
        features.push({ type: 'Feature', id, properties: entry.properties, geometry: geometry(entry) })
      source.setData({ type: 'FeatureCollection', features })
    } else {
      this.changes(diff)
      if (diff.add || diff.update || diff.remove) source.updateData(diff)
    }
    this.current = this.next
    this.next = new Map()
    this.repeats.clear()
  }

  private hasRetainedGeometry() {
    for (const [id, entry] of this.next) {
      const old = this.current.get(id)
      if (old === entry || old && sameGeometry(old, entry)) return true
    }
    return false
  }

  private changes(diff: GeoJSONSourceDiff) {
    for (const id of this.current.keys()) {
      if (!this.next.has(id)) (diff.remove ??= []).push(id)
    }
    for (const [id, entry] of this.next) {
      const old = this.current.get(id)
      if (old === entry) continue
      if (!old) {
        const feature: Feature = { type: 'Feature', id, properties: entry.properties, geometry: geometry(entry) }
        ;(diff.add ??= []).push(feature)
        continue
      }
      const update: GeoJSONFeatureDiff = { id }
      if (!sameGeometry(old, entry)) update.newGeometry = geometry(entry)
      for (const key in entry.properties) {
        const value = entry.properties[key]
        if (value !== old.properties[key] && value !== undefined)
          (update.addOrUpdateProperties ??= []).push({ key, value })
      }
      for (const key in old.properties) {
        if (old.properties[key] !== undefined && entry.properties[key] === undefined)
          (update.removeProperties ??= []).push(key)
      }
      if (update.newGeometry || update.addOrUpdateProperties || update.removeProperties)
        (diff.update ??= []).push(update)
    }
  }
}

function sameGeometry(old: Entry, entry: Entry) {
  return samePoint(old.from, entry.from) && (old.to && entry.to ? samePoint(old.to, entry.to) : old.to === entry.to)
}

export function routePosition(from: Position, to: Position, fraction: number): [number, number] {
  const difference = to.longitude - from.longitude
  const longitude = Math.abs(difference) > 180 ? difference - Math.sign(difference) * 360 : difference
  return [from.longitude + fraction * longitude, from.latitude + fraction * (to.latitude - from.latitude)]
}

function routeLine(from: Position, to: Position): LineString | MultiLineString {
  const start = routePosition(from, to, 0)
  const end = routePosition(from, to, 1)
  if (Math.abs(end[0]) <= 180) return { type: 'LineString', coordinates: [start, end] }

  const edge = Math.sign(end[0]) * 180
  const fraction = (edge - start[0]) / (end[0] - start[0])
  const latitude = routePosition(from, to, fraction)[1]
  const segments: [[number, number], [number, number]][] = [
    [start, [edge, latitude]],
    [[-edge, latitude], [to.longitude, to.latitude]],
  ]
  return { type: 'MultiLineString', coordinates: segments.filter(([a, b]) => a[0] !== b[0] || a[1] !== b[1]) }
}

export function supplyRoutes(supplyLines: RouteSource, paths: import('./api').SupplyPath[],
  region: (id: string) => (Position & { id: string }) | undefined) {
  const nodes = new Set<string>()
  for (const p of paths) {
    const color = p.mode === 'airport' ? '#ef98e7' : p.mode === 'land' ? '#ffbe50' : '#54dafa'
    for (const [i, id] of p.regions.entries()) {
      const here = region(id)
      if (!here) continue
      if (!nodes.has(id)) supplyLines.put(id, here, undefined, {})
      nodes.add(id)
      const prev = i && region(p.regions[i - 1]!)
      if (prev) supplyLines.put(p.country + '/' + p.mode + '/' + prev.id + '/' + id, prev, here, { color })
    }
  }
}
