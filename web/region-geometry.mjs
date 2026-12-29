import { readFileSync } from 'node:fs'
import { exteriorEdges } from '../scripts/atlas-topology.mjs'

const rings = g => g.type === 'Polygon' ? g.coordinates : g.coordinates.flat()
const minimumRun = 16
const cross = (a, b, c) => (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0])
const cosLat = latitude => Math.cos(latitude * Math.PI / 180)
const km = (a, b) => 111 * Math.hypot((a[0] - b[0]) * cosLat((a[1] + b[1]) / 2), a[1] - b[1])

// Keep ordinary atlas detail, even for small islands. A survey insert has
// a sustained run of sub-kilometre edges, possibly across the ring closure.
function dense(ring) {
  const n = ring.length - 1
  if (n < minimumRun) return false
  let count = 0
  for (let i = 0; i < n + minimumRun - 1; i++) {
    count = km(ring[i % n], ring[i % n + 1]) < 1 ? count + 1 : 0
    if (count >= minimumRun) return true
  }
  return false
}

function inside(a, b, c, p) {
  const x = cross(a, b, p), y = cross(b, c, p), z = cross(c, a, p)
  return x >= 0 && y >= 0 && z >= 0 || x <= 0 && y <= 0 && z <= 0
}

// Generalize only the display copy. The audited reconstruction remains
// available to the simulation and offline calibration at survey resolution.
export function regionGeometry(source) {
  const affected = source.features.filter(f => rings(f.geometry).some(dense))
  if (!affected.length) return source
  const surveys = [new URL('../data/inputs/czech-cadastres-2015.geojson', import.meta.url)]
  const markers = surveys.flatMap(file => JSON.parse(readFileSync(file, 'utf8')).features
    .map(f => f.properties.referencePoint))
  const replacements = new Map()
  for (const group of Map.groupBy(affected, f => f.properties.countryId).values()) {
    generalize(group, markers, replacements)
  }
  return { ...source, features: source.features.map(f => replacements.get(f) ?? f) }
}

function generalize(affected, markers, replacements) {
  const points = new Map()
  function vertex(p) {
    const key = p.join()
    if (!points.has(key)) points.set(key, { p, links: new Set(), area: Infinity })
    return points.get(key)
  }
  // Both regions use the same vertices. Lock long atlas edges, junctions
  // and every edge facing a different country or an unmodified region.
  for (const f of affected) for (const ring of rings(f.geometry)) {
    const line = ring.map(vertex)
    for (let i = 1; i < line.length; i++) {
      const a = line[i - 1], b = line[i]
      a.links.add(b)
      b.links.add(a)
      if (km(a.p, b.p) > 3) a.fixed = b.fixed = true
    }
  }
  for (const edge of exteriorEdges(affected)) {
    for (const key of edge.split('/')) points.get(key).fixed = true
  }

  // Visvalingam–Whyatt by triangle area in km². A shortcut must never
  // sweep across a survey reference point or another part of the border.
  const active = new Set(points.values())
  function update(v) {
    if (v.fixed || v.links.size !== 2) return
    const [a, b] = v.links
    v.area = Math.abs(cross(a.p, v.p, b.p)) * cosLat(v.p[1]) * 111 ** 2 / 2
  }
  for (const v of active) update(v)
  for (;;) {
    let target, min = 4
    for (const v of active) if (v.area < min) {
      target = v
      min = v.area
    }
    if (!target) break
    const [a, b] = target.links
    if (a.links.has(b) || markers.some(p => inside(a.p, target.p, b.p, p)) ||
        active.values().some(v => v !== target && v !== a && v !== b && inside(a.p, target.p, b.p, v.p))) {
      target.fixed = true
      target.area = Infinity
      continue
    }
    active.delete(target)
    a.links.delete(target)
    b.links.delete(target)
    a.links.add(b)
    b.links.add(a)
    update(a)
    update(b)
  }
  function reduce(ring) {
    const kept = ring.slice(0, -1).filter(p => active.has(vertex(p)))
    return [...kept, kept[0]]
  }
  for (const f of affected) {
    const { type, coordinates } = f.geometry
    const polygon = lines => lines.map(reduce)
    const result = type === 'Polygon' ? polygon(coordinates) : coordinates.map(polygon)
    replacements.set(f, { ...f, geometry: { type, coordinates: result } })
  }
}
