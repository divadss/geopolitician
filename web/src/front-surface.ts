import type { FeatureCollection, Position } from 'geojson'
import type { ContactView, FieldPoint } from './api'
import type { LngLat, Shape } from './map-overlays'

type Axis = (depth: number, along: number) => LngLat
type Edge = { low: number; high: number; start: number; slope: number; lake: number }
type Span = { left: Edge; right: Edge }
type Slice = { low: number; high: number; spans: Span[] }
type Strip = Slice & { from: number; to: number }
type Profile = Pick<ContactView, 'lanes' | 'widthKm'>
type Side = 'A' | 'B'
type Surface = {
  at: (p: FieldPoint, side?: Side) => LngLat | undefined
  lines: LngLat[][][]
  zones: FeatureCollection['features']
}

export function occupyingCountry(line: ContactView) {
  const side = line.control?.nonSovereign
  if (!side || line.control?.domestic) return
  return side === 'A' ? line.countryA : line.countryB ?? undefined
}

// A sector is one equal share of the model front. Screen area varies
// with the shoreline and projection, so never count pixels for the key.
export function controlReading(line: ContactView) {
  const { control, lanes, gaps } = line
  if (!control || !lanes.length || gaps?.length !== lanes.length) return
  const side = control.nonSovereign
  let total = 0, disputed = 0, maximum = 0, sector = 0
  for (const [i, middle] of lanes.entries()) {
    const gap = gaps[i]!
    const share = side ? Math.max(0, (side === 'A' ? middle : 1 - middle) - gap / 2) : 0
    total += share
    disputed += gap
    if (share > maximum) {
      maximum = share
      sector = i
    }
  }
  return { side, domestic: control.domestic, occupied: total / lanes.length, gap: disputed / lanes.length, sector }
}

const epsilon = 1e-10
const x = (edge: Edge, y: number) => edge.start + (y - edge.low) * edge.slope
const mix = (a: number, b: number, t: number) => a + t * (b - a)
const clamp = (v: number, max: number) => Math.min(max, Math.max(0, v))

// Work in the same frame as the simulation. The along axis measures
// frontage in kilometres. In the perpendicular direction the report gives
// fractions of the land, not distances from the centre of a square.
function outline(area: Shape, point: Axis) {
  const edges: Edge[] = []
  const [ox, oy] = point(0, 0), [a, b] = point(1, 0), [c, d] = point(0, 1)
  const scale = (a - ox) * (d - oy) - (b - oy) * (c - ox)
  if (!scale) return edges
  function polygon(rings: Position[][], lake: number) {
    for (const ring of rings) {
      let u = 0, v = 0
      for (let i = 0; i < ring.length; i++) {
        const p = ring[i]!, dx = p[0]! - ox, dy = p[1]! - oy
        const depth = (dx * (d - oy) - dy * (c - ox)) / scale
        const along = (dy * (a - ox) - dx * (b - oy)) / scale
        if (i && Math.abs(along - v) > epsilon) {
          edges.push({ low: Math.min(v, along), high: Math.max(v, along), start: v < along ? u : depth,
            slope: (depth - u) / (along - v), lake })
        }
        u = depth
        v = along
      }
    }
  }
  const g = area.geometry
  if (g.type === 'Polygon') polygon(g.coordinates, 0)
  if (g.type === 'MultiPolygon') for (const p of g.coordinates) polygon(p, 0)
  area.water?.forEach((rings, i) => polygon(rings, i + 1))
  return edges.sort((a, b) => a.low - b.low)
}

// Between two consecutive vertices the order of the edges is fixed,
// except where an independent lake outline cuts the shore. Split there
// too, so no triangle can bridge water, a hole or a neighbouring region.
function sections(edges: Edge[], cuts: number[], low: number, high: number) {
  let active: Edge[] = []
  for (const edge of edges) {
    if (edge.low >= high) break
    if (edge.high <= low) continue
    active = active.filter(e => e.high > edge.low)
    if (edge.low > low) cuts.push(edge.low)
    if (edge.high < high) cuts.push(edge.high)
    for (const e of active) {
      if (e.lake === edge.lake || e.slope === edge.slope) continue
      const y = edge.low + (edge.start - x(e, edge.low)) / (e.slope - edge.slope)
      if (y > edge.low && y > low && y < high && y < e.high && y < edge.high) cuts.push(y)
    }
    active.push(edge)
  }
  cuts.sort((a, b) => a - b)
  const result: Slice[] = []
  active = []
  let first = 0
  for (let i = 1; i < cuts.length; i++) {
    const from = cuts[i - 1]!, to = cuts[i]!, y = (from + to) / 2
    if (to - from < epsilon) continue
    while (first < edges.length && edges[first]!.low <= y) active.push(edges[first++]!)
    active = active.filter(e => e.high > y).sort((a, b) => x(a, y) - x(b, y))
    const water = new Set<number>(), spans: Span[] = []
    let land = false, left: Edge | undefined
    for (const e of active) {
      if (!e.lake) land = !land
      else if (!water.delete(e.lake)) water.add(e.lake)
      if (land && !water.size) left = e
      else if (left) {
        if (x(e, y) > x(left, y) + epsilon) spans.push({ left, right: e })
        left = undefined
      }
    }
    if (spans.length) result.push({ low: from, high: to, spans })
  }
  return result
}

function length(spans: Span[], y: number) {
  let width = 0
  for (const s of spans) width += Math.max(0, x(s.right, y) - x(s.left, y))
  return width
}

// An island chain can have entire cross-sections with no land. Distribute
// the sectors over the remaining frontage, preserving all the gaps on the
// map. Split at every sector boundary and centre for linear interpolation.
function frontage(slices: Slice[], low: number, high: number, n: number) {
  let total = 0
  for (const s of slices) if (s.low >= low && s.high <= high) total += s.high - s.low
  const strips: Strip[] = []
  if (!total) return strips
  let distance = 0
  for (const s of slices) {
    if (s.high <= low || s.low >= high) {
      // Full control may extend past the ends of the fighting front.
      const end = s.high <= low ? 0 : 1
      strips.push({ ...s, from: end, to: end })
      continue
    }
    let from = distance / total, y = s.low
    distance += s.high - s.low
    const to = distance / total
    for (let k = Math.floor(from * 2 * n) + 1; k / (2 * n) < to - epsilon; k++) {
      const t = k / (2 * n)
      if (t <= from + epsilon) continue
      const next = y + (t - from) * total
      strips.push({ low: y, high: next, from, to: t, spans: s.spans })
      y = next
      from = t
    }
    strips.push({ low: y, high: s.high, from, to, spans: s.spans })
  }
  return strips
}

function sample(values: number[], along: number) {
  const i = clamp(along * values.length - .5, values.length - 1), a = Math.floor(i)
  return mix(values[a]!, values[Math.ceil(i)]!, i - a)
}

function surface(area: Shape, point: Axis, report: ContactView, profile: Profile): Surface | undefined {
  const edges = outline(area, point)
  let min = Infinity, max = -Infinity
  for (const e of edges) if (!e.lake) {
    min = Math.min(min, e.low)
    max = Math.max(max, e.high)
  }
  const low = Math.max(0, min), high = Math.min(1, max)
  const { lanes } = profile, n = lanes.length
  if (!n || high - low <= epsilon) return
  const side = report.control!.nonSovereign
  const current = profile === report
  const allHeld = current && side && lanes.every(v => v === (side === 'A' ? 1 : 0))
  const full = allHeld && !report.control!.limited
  const slices = full ? sections(edges, [min, low, high, max], min, max) : sections(edges, [low, high], low, high)
  const strips = frontage(slices, low, high, n)
  if (!strips.length) return
  const lines: LngLat[][][] = Array.from({ length: n }, () => [])
  const held: LngLat[][][] = [], disputed: LngLat[][][] = []
  const gaps = current && report.gaps?.length === n ? report.gaps : undefined
  const edge = lanes.every(d => d === 1) || lanes.every(d => d === 0)
  if (!edge || allHeld) {
    for (const { low: y0, high: y1, spans, from: t0, to: t1 } of strips) {
      const i = clamp(Math.floor((t0 + t1) * .5 * n), n - 1)
      const w0 = length(spans, y0), w1 = length(spans, y1)
      const gap0 = gaps ? sample(gaps, t0) * w0 / 2 : 0, gap1 = gaps ? sample(gaps, t1) * w1 / 2 : 0
      let m0 = sample(lanes, t0) * w0, m1 = sample(lanes, t1) * w1
      for (const { left, right } of spans) {
        const a = x(left, y0), b = x(left, y1)
        const r0 = Math.max(0, x(right, y0) - a), r1 = Math.max(0, x(right, y1) - b)
        // Within a trapezoid each limit is linear. Cut at every entry or
        // exit, including a limit that crosses more than one island.
        const stops = [0, 1]
        function crossing(start: number, end: number) {
          if (start * end < 0) stops.push(start / (start - end))
        }
        for (const k of gaps ? [-1, 0, 1] : [0]) {
          crossing(m0 + k * gap0, m1 + k * gap1)
          crossing(m0 + k * gap0 - r0, m1 + k * gap1 - r1)
        }
        stops.sort((a, b) => a - b)
        const cut = (t: number) => {
          const start = mix(a, b, t), width = mix(r0, r1, t), centre = mix(m0, m1, t), gap = mix(gap0, gap1, t)
          const project = (v: number) => point(start + clamp(v, width), mix(y0, y1, t))
          return { width, centre, gap, project }
        }
        let p = cut(0)
        for (let j = 1; j < stops.length; j++) {
          const q = cut(stops[j]!)
          if (stops[j]! - stops[j - 1]! > epsilon) {
            const centre = p.centre + q.centre, width = p.width + q.width, gap = p.gap + q.gap
            if (!edge && centre >= -epsilon && centre <= width + epsilon)
              lines[i]!.push([p.project(p.centre), q.project(q.centre)])
            function band(rings: LngLat[][][], l0: number, r0: number, l1: number, r1: number) {
              if (clamp(r0, p.width) - clamp(l0, p.width) + clamp(r1, q.width) - clamp(l1, q.width) <= epsilon) return
              const origin = p.project(l0)
              rings.push([[origin, p.project(r0), q.project(r1), q.project(l1), origin]])
            }
            if (gaps && gap > epsilon) band(disputed, p.centre - p.gap, p.centre + p.gap, q.centre - q.gap, q.centre + q.gap)
            if (gaps && side === 'A') band(held, 0, p.centre - p.gap, 0, q.centre - q.gap)
            if (gaps && side === 'B') band(held, p.centre + p.gap, p.width, q.centre + q.gap, q.width)
          }
          p = q
        }
        m0 -= r0
        m1 -= r1
      }
    }
  }
  const zones: FeatureCollection['features'] = []
  function add(control: string, coordinates: LngLat[][][]) {
    const controller = control === 'gap' ? undefined : occupyingCountry(report)
    if (coordinates.length) zones.push({ type: 'Feature', properties: { control, controller },
      geometry: { type: 'MultiPolygon', coordinates } })
  }
  if (side) add(side, held)
  add('gap', disputed)
  // The original direction of advance can point out to sea after a region
  // falls. Use the displaced side's last land supply leg for this date.
  const approach = current && edge && !report.control!.limited && (lanes[0] === 1 ? report.routeB : report.routeA)?.at(-1)
  const border = approach && area.border?.(approach, lanes[0]!, profile.widthKm)
  function at(p: FieldPoint, flank?: Side) {
    const anchored = border && border(p)
    if (anchored) return anchored
    let a = 0, b = strips.length - 1
    while (a < b) {
      const mid = (a + b) >>> 1
      if (strips[mid]!.to < p.along || strips[mid]!.to === 0) a = mid + 1
      else b = mid
    }
    const slice = strips[a]!
    // At an island tip a slice can be exactly zero wide. Take the nearest
    // interior point, otherwise a sector on that shore would disappear.
    let t = clamp((p.along - slice.from) / (slice.to - slice.from), 1)
    if (t <= epsilon && (strips[a - 1]?.high !== slice.low || length(slice.spans, slice.low) <= epsilon)) t = 1e-6
    if (t >= 1 - epsilon && (strips[a + 1]?.low !== slice.high || length(slice.spans, slice.high) <= epsilon)) t = 1 - 1e-6
    const y = mix(slice.low, slice.high, t)
    const total = length(slice.spans, y)
    let distance = total * p.depth
    if (flank && gaps) {
      // Deployment uses the sector's held depth. Between neighbouring
      // centres the drawn strip can narrow. Preserve the unit's relative
      // setback there instead of placing it across the unheld strip.
      const held = (middle: number, gap: number) => Math.max(0, (flank === 'A' ? middle : 1 - middle) - gap / 2)
      const widthAt = (v: number, u: number) => length(slice.spans, v) * held(sample(lanes, u), sample(gaps!, u))
      const local = mix(widthAt(slice.low, slice.from), widthAt(slice.high, slice.to), t)
      const i = clamp(Math.floor(p.along * n), n - 1), reported = held(lanes[i]!, gaps[i]!)
      if (reported > epsilon && local < reported * total) {
        const depth = flank === 'A' ? p.depth : 1 - p.depth
        const behind = local * clamp(depth / reported, 1)
        distance = flank === 'A' ? behind : total - behind
      }
    }
    for (const s of slice.spans) {
      const start = x(s.left, y), width = x(s.right, y) - start
      if (width <= epsilon) continue
      if (distance <= width + epsilon) {
        const margin = Math.min(1e-8, width / 4)
        return point(start + Math.max(margin, Math.min(width - margin, distance)), y)
      }
      distance -= width
    }
  }
  return { lines, zones, at }
}

// One projection for the line, the colour bands, the pins and yesterday's
// movements. Neither the camera nor a tile edge is part of the key.
const cache = new WeakMap<Shape, WeakMap<Profile, Surface | null>>()
export function frontSurface(area: Shape, point: Axis, report: ContactView, profile: Profile = report) {
  if (!area.water || !report.control) return
  let byProfile = cache.get(area)
  if (!byProfile) cache.set(area, byProfile = new WeakMap())
  if (!byProfile.has(profile)) byProfile.set(profile, surface(area, point, report, profile) ?? null)
  return byProfile.get(profile) ?? undefined
}
