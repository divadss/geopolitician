// Simplify in screen pixels before clipping to tiles. A vertex shared by two
// countries or by a country and its regions must survive on both sides.
export function overviewGeometry(layers) {
  const points = new Map()
  const rings = []
  function vertex(coord) {
    const key = coord.join(',')
    let p = points.get(key)
    if (!p) {
      const [lon, lat] = coord
      const y = Math.asinh(Math.tan(Math.max(-85.051129, Math.min(85.051129, lat)) * Math.PI / 180))
      p = { coord, x: lon * 512 / 360, y: y * 256 / Math.PI, keep: false }
      points.set(key, p)
    }
    return p
  }
  function ring(coords) {
    const line = coords.map(vertex)
    rings.push(line)
    line[0].keep = true
    for (let i = 1; i < line.length - 1; i++) {
      const p = line[i]
      const a = line[i - 1], b = line[i + 1]
      if (!p.a) { p.a = a; p.b = b }
      else if (!(p.a === a && p.b === b || p.a === b && p.b === a)) p.keep = true
    }
    return line
  }
  function mapRings(data, transform) {
    return { ...data, features: data.features.map(f => {
      const { type, coordinates } = f.geometry
      const polygon = lines => lines.map(transform)
      return { ...f, geometry: { type, coordinates: type === 'Polygon' ? polygon(coordinates) : coordinates.map(polygon) } }
    }) }
  }
  const indexed = layers.map(data => mapRings(data, ring))
  // Refine from coarse to fine. Ring starts and junctions are fixed anchors.
  return function atZoom(z) {
    const tolerance = (0.25 / 2 ** z) ** 2
    for (const line of rings) {
      let first = 0
      for (let i = 1; i < line.length; i++) {
        if (!line[i].keep) continue
        if (i > first + 1) simplify(line, first, i, tolerance)
        first = i
      }
      // Never discard an island or a hole, even if it is smaller than a pixel.
      const kept = line.filter(p => p.keep)
      if (kept.length < 4 || Math.sign(area(kept)) !== Math.sign(area(line))) {
        for (const p of line) p.keep = true
      }
    }
    return indexed.map(data => mapRings(data, line => line.filter(p => p.keep).map(p => p.coord)))
  }
}

function area(line) {
  let sum = 0
  for (let i = 1; i < line.length; i++) sum += line[i - 1].x * line[i].y - line[i].x * line[i - 1].y
  return sum
}

// Douglas–Peucker on an arc between fixed vertices.
function simplify(line, first, last, limit) {
  const a = line[first], b = line[last]
  const dx = b.x - a.x, dy = b.y - a.y
  const length = dx * dx + dy * dy
  let best = limit, split = -1
  for (let i = first + 1; i < last; i++) {
    const x = line[i].x - a.x, y = line[i].y - a.y
    const t = length ? Math.max(0, Math.min(1, (x * dx + y * dy) / length)) : 0
    const distance = (x - dx * t) ** 2 + (y - dy * t) ** 2
    if (distance > best) { best = distance; split = i }
  }
  if (split < 0) return
  line[split].keep = true
  simplify(line, first, split, limit)
  simplify(line, split, last, limit)
}
