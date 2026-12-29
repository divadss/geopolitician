import type { FeatureCollection, Geometry, MultiLineString, Position } from 'geojson'
import type { AtlasCountry, AtlasRegion } from './api'

type Region = { id: string; countryId: string }
type Area = { geometry: Geometry; properties: Region }
type Arc = [region: string, neighbour: string | null, country: string | null, points: Position[]]
type Edge = { region: Region; other?: Region }
export type Transfer = { regionId: string; sovereign: string }
type Boundaries = FeatureCollection<MultiLineString, { left: string; right: string }>

// The two sides of every shared segment have identical original coordinates.
// Index them before clipping or simplifying. A tile edge must never turn into
// a border. Store consecutive segments with the same neighbour as one arc.
export function borderFiles(areas: Area[]) {
  const edges = new Map<string, Edge>()
  const rings: { region: Region; points: Position[]; links: Edge[] }[] = []
  for (const { properties: region, geometry } of areas) {
    const outlines = geometry.type === 'Polygon' ? geometry.coordinates :
      geometry.type === 'MultiPolygon' ? geometry.coordinates.flat() : []
    for (const points of outlines) {
      const links: Edge[] = []
      let previous = points[0]!.join()
      for (let i = 1; i < points.length; i++) {
        const next = points[i]!.join()
        const key = previous < next ? previous + '/' + next : next + '/' + previous
        const adjacent = edges.get(key)
        const edge: Edge = { region }
        if (adjacent) {
          adjacent.other = region
          edge.other = adjacent.region
        } else edges.set(key, edge)
        links.push(edge)
        previous = next
      }
      rings.push({ region, points, links })
    }
  }
  const countries = new Map<string, Arc[]>()
  for (const { region, points, links } of rings) {
    const { id, countryId } = region
    const arcs = countries.get(countryId) ?? []
    countries.set(countryId, arcs)
    let arc: Arc | undefined
    for (const [i, { other }] of links.entries()) {
      // Only one copy of an interior arc is needed in the country's file.
      if (other?.countryId === countryId && other.id <= id) {
        arc = undefined
        continue
      }
      if (!arc || arc[1] !== (other?.id ?? null)) {
        arc = [id, other?.id ?? null, other?.countryId ?? null, [points[i]!]]
        arcs.push(arc)
      }
      arc[3].push(points[i + 1]!)
    }
  }
  return countries
}

export function changedCountries(opening: Pick<AtlasCountry, 'id' | 'regions'>[], transfers: Transfer[]) {
  const receiving = new Set(transfers.map(t => t.sovereign))
  const moved = new Set(transfers.map(t => t.regionId))
  return opening.filter(c => receiving.has(c.id) || c.regions.some(r => moved.has(r.id))).map(c => c.id)
}

// Replace only the original outlines that gained or lost territory.
// Two regions in the same union no longer share an international border.
export function changedBorders(files: Map<string, Arc[]>, transfers: Transfer[]): Boundaries {
  const owners = new Map(transfers.map(t => [t.regionId, t.sovereign]))
  const grouped = new Map<string, Boundaries['features'][number]>()
  for (const [country, arcs] of files) {
    for (const [id, neighbour, other, line] of arcs) {
      if (other && country > other && files.has(other)) continue
      const left = owners.get(id) ?? country
      const right = neighbour && other ? owners.get(neighbour) ?? other : ''
      if (left === right) continue
      const key = left + '/' + right
      let feature = grouped.get(key)
      if (!feature) {
        feature = { type: 'Feature', properties: { left, right }, geometry: { type: 'MultiLineString', coordinates: [] } }
        grouped.set(key, feature)
      }
      feature.geometry.coordinates.push(line)
    }
  }
  return { type: 'FeatureCollection', features: [...grouped.values()] }
}

// Use a retained interior point to find a horizontal span inside the
// revised state. Do not fit a country name across another state's land.
function labelSpan(anchor: AtlasRegion, outlines?: MultiLineString[]) {
  const { longitude, latitude } = anchor
  let west = -Infinity, east = Infinity
  for (const geometry of outlines ?? []) {
    for (const line of geometry.coordinates) for (let i = 1; i < line.length; i++) {
      const a = line[i - 1]!, b = line[i]!
      if ((a[1]! > latitude) === (b[1]! > latitude)) continue
      let x = a[0]! + (b[0]! - a[0]!) * (latitude - a[1]!) / (b[1]! - a[1]!)
      x += 360 * Math.round((longitude - x) / 360)
      if (x < longitude) west = Math.max(west, x)
      else east = Math.min(east, x)
    }
  }
  if (!Number.isFinite(east - west) || west >= east) return
  return { longitude: (west + east) / 2, latitude, width: (east - west) * 512 / 360 }
}

export function holdings(opening: AtlasCountry[], transfers: Transfer[], data: Boundaries,
  interior: (area: AtlasRegion) => AtlasRegion, states: readonly { id: string }[] = []) {
  const owners = new Map(transfers.map(t => [t.regionId, t.sovereign]))
  const territory = new Map<string, AtlasRegion[]>()
  const labels = new Map<string, ReturnType<typeof labelSpan>>()
  const changed: AtlasCountry[] = []
  for (const id of owners.values()) territory.set(id, [])
  for (const country of opening) {
    const lost = country.regions.some(r => owners.has(r.id) && owners.get(r.id) !== country.id)
    if (!lost && !territory.has(country.id)) continue
    if (lost) {
      if (!territory.has(country.id)) territory.set(country.id, [])
      changed.push(country)
    }
    for (const area of country.regions) territory.get(owners.get(area.id) ?? country.id)!.push(area)
  }
  // A shared boundary contributes to both sides. Index each arc group once,
  // even when a large number of states separate on the same day.
  const outlines = new Map<string, MultiLineString[]>()
  for (const { properties: { left, right }, geometry } of data.features) {
    for (const id of [left, right]) if (territory.has(id)) {
      const lines = outlines.get(id)
      if (lines) lines.push(geometry)
      else outlines.set(id, [geometry])
    }
  }
  // Prefer retained land. A full exchange can leave a country with only
  // newly acquired regions, including ones later in the atlas directory.
  for (const country of changed) {
    let nearest: AtlasRegion | undefined, distance = Infinity
    const scale = Math.cos(country.latitude * Math.PI / 180)
    const retained = country.regions.filter(r => (owners.get(r.id) ?? country.id) === country.id)
    for (const area of retained.length ? retained : territory.get(country.id)!) {
      const x = area.longitude - country.longitude
      const d = Math.hypot((x - 360 * Math.round(x / 360)) * scale, area.latitude - country.latitude)
      if (d < distance) { nearest = area; distance = d }
    }
    labels.set(country.id, nearest && labelSpan(interior(nearest), outlines.get(country.id)))
  }
  // New sovereigns have no original atlas label. Fit their name on the
  // widest continuous transect through an owned region's interior point.
  // A ceded capital, enclave or strait must not inflate the available width.
  for (const { id } of states) {
    let best: ReturnType<typeof labelSpan>
    for (const area of territory.get(id) ?? []) {
      const site = labelSpan(interior(area), outlines.get(id))
      if (site && (!best || site.width > best.width)) best = site
    }
    labels.set(id, best)
  }
  const regions = new Map([...territory].map(([id, areas]) => [id, areas.map(r => r.id)]))
  // The directory still opens a member's profile after unification.
  // Only the union has an international outline on the political map.
  function selection(owner: string, unions?: { id: string; members: string[] }[]) {
    const sovereign = unions?.find(u => u.members.includes(owner))?.id ?? owner
    const areas = regions.get(sovereign)
    if (areas) return { sovereign, areas }
  }
  return { selection, labels, replaced: changed.map(c => c.id) }
}

// Historical playback may cross the same boundary change repeatedly.
// Only retain completed files, never a request cancelled by a newer day.
const recent = new Map<string, Arc[]>()
export async function loadBorders(ids: string[], transfers: Transfer[], tiled: boolean,
  asset: (name: string) => string, signal: AbortSignal) {
  async function load(name: string) {
    const response = await fetch(asset(name), { signal })
    if (!response.ok) throw Error('Border data unavailable')
    return response.json()
  }
  if (tiled) {
    try {
      const files = await Promise.all(ids.map(async id => {
        const path = 'tiles/borders/' + id + '.json', key = asset(path)
        const arcs: Arc[] = recent.get(key) ?? await load(path)
        recent.delete(key)
        recent.set(key, arcs)
        if (recent.size > 12) recent.delete(recent.keys().next().value!)
        return [id, arcs] as const
      }))
      return changedBorders(new Map(files), transfers)
    } catch (reason) {
      if (signal.aborted) throw reason
      // An older cached atlas can still supply the original region rings.
    }
  }
  const files = borderFiles((await load('regions.geojson')).features)
  return changedBorders(new Map(ids.map(id => [id, files.get(id) ?? []])), transfers)
}
