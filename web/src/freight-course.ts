// Chart the passage sequence already booked by the simulation. The lines
// are schematic sea lanes. Positions are snapshots of a group of cargoes.
export type Point = [number, number]
export type Water = { scale: number; runs: string }
export type Sailing = { from: Point; to: Point; via: string[] }

import waypoints from '../../data/catalogs/sea-passages.json' with { type: 'json' }
export const passages: Record<string, Point> = Object.fromEntries(
  Object.entries(waypoints).map(([name, p]) => [name, [p[0]!, p[1]!] as Point]))

// Narrow channels can disappear between two samples of the atlas.
const channels: Point[][] = [
  [[32.3, 31.7], [32.35, 30.6], [32.55, 29.9], [33.7, 27.5]],
  [[-79.95, 9.55], [-79.8, 9.16], [-79.55, 8.7], [-79.3, 8.1]],
  [[-6.2, 35.95], [-5.45, 35.95], [-4.7, 36.2]],
  [[10.5, 57.8], [11, 55.35], [10.85, 54.65], [12.4, 54.5], [14, 55.1]],
  [[25.5, 39.5], [26.2, 40], [26.8, 40.4], [28.2, 40.7], [29.05, 40.95], [29.15, 41.3], [29.5, 42]],
  [[99, 4], [101.4, 2.45], [103.6, 1.15], [104.4, 1.2], [105, 2]],
  [[42.5, 13.8], [43.3, 12.6], [43.55, 12.4], [45, 12]],
  [[55, 26.2], [56.4, 26.55], [57, 26.3], [57.2, 25.5]],
  [[105, -7], [105.65, -5.9], [106.3, -5.35]],
  [[1, 50.55], [1.5, 51], [2, 51.45]],
  [[15.8, 38.4], [15.57, 38.15], [15.7, 37.7]],
]

export function shippingCourses({ scale, runs }: Water) {
  const width = 360 * scale, height = 140 * scale, size = width * height
  const water = new Uint8Array(size)
  const bytes = atob(runs)
  for (let i = 0, offset = 0; i < bytes.length; i += 2) {
    const n = bytes.charCodeAt(i) + (bytes.charCodeAt(i + 1) << 8)
    if (!(i & 2)) water.fill(1, offset, offset + n)
    offset += n
  }
  const cell = (x: number, y: number) => y * width + (x + width) % width
  const row = (a: number) => Math.floor(a / width)
  const delta = (a: number, b: number) => ((b % width - a % width + 1.5 * width) % width) - width / 2
  const locate = ([x, y]: Point) => cell(Math.floor((x + 180) * scale), Math.max(0, Math.min(height - 1, Math.floor((y + 62) * scale))))
  const point = (a: number): Point => [(a % width + .5) / scale - 180, (row(a) + .5) / scale - 62]
  function walk(a: number, b: number, write = false) {
    const x = a % width, y = row(a), dx = delta(a, b), dy = row(b) - y
    const steps = Math.max(Math.abs(dx), Math.abs(dy))
    for (let i = 0; i <= steps; i++) {
      const t = steps ? i / steps : 0
      const p = cell(Math.round(x + t * dx), Math.round(y + t * dy))
      if (write) water[p] = 1
      else if (!water[p]) return false
    }
    return true
  }
  for (const channel of channels)
    for (let i = 1; i < channel.length; i++) walk(locate(channel[i - 1]!), locate(channel[i]!), true)

  // Exclude isolated lakes when looking for the closest seaward approach.
  const queue = new Int32Array(size)
  function flood(start: number, code: number) {
    queue[0] = start
    water[start] = code
    let end = 1
    for (let k = 0; k < end; k++) {
      const a = queue[k]!, x = a % width, y = row(a)
      for (let v = y - 1; v <= y + 1; v++) {
        for (let u = x - 1; u <= x + 1; u++) {
          const b = cell(u, v)
          if (water[b] !== 1) continue
          queue[end++] = b
          water[b] = code
        }
      }
    }
  }
  flood(locate([-25, 30]), 2)
  flood(locate([51.4, 41.6]), 3)
  for (let i = 0; i < size; i++) if (water[i] === 1) water[i] = 0

  // Only a leg ending at the lock may use the cut through the isthmus.
  // This includes the visibility and arc checks when smoothing the path.
  const locks = [locate(passages.Panama!), locate(passages.Suez!)]
  const approaches = new Map<number, number>()
  function approach(p: Point) {
    const a = locate(p)
    if (water[a]) return a
    const cached = approaches.get(a)
    if (cached !== undefined) return cached
    const x = a % width, y = row(a)
    for (let r = 1; r < scale * 15; r++) {
      let best = -1, distance = Infinity
      for (let v = -r; v <= r; v++) {
        for (let u = -r; u <= r; u++) {
          if (Math.max(Math.abs(u), Math.abs(v)) !== r) continue
          const c = cell(x + u, y + v)
          if (!water[c] || u * u + v * v >= distance) continue
          distance = u * u + v * v
          best = c
        }
      }
      if (best >= 0) { approaches.set(a, best); return best }
    }
    return -1
  }

  // Search in a worker. Reuse typed arrays and label visits by query so a
  // short crossing does not clear or allocate an entire world grid.
  const seen = new Int32Array(size), parent = new Int32Array(size)
  const cost = new Float64Array(size), rank = new Float64Array(size)
  const cosine = Float64Array.from({ length: height }, (_, i) =>
    Math.cos(((i + .5) / scale - 62) * Math.PI / 180))
  const cache = new Map<number, Point[]>()
  let generation = 0

  // Draw long ocean crossings as great-circle arcs when every segment
  // clears the coast. At high latitudes the shorter track may run over land.
  function arc(a: Point, b: Point, offshore = false): Point[] {
    const rad = Math.PI / 180
    const latA = a[1] * rad, latB = b[1] * rad
    const x = longitudeChange(a, b) * rad
    const angle = Math.acos(Math.max(-1, Math.min(1, Math.sin(latA) * Math.sin(latB) +
      Math.cos(latA) * Math.cos(latB) * Math.cos(x))))
    if (angle < 8 * rad || angle > 170 * rad) return [b]
    const count = Math.ceil(angle / (3 * rad))
    const result: Point[] = []
    let last = locate(a)
    for (let i = 1; i <= count; i++) {
      const t = i / count, u = Math.sin((1 - t) * angle), v = Math.sin(t * angle)
      const east = v * Math.cos(latB) * Math.sin(x)
      const forward = u * Math.cos(latA) + v * Math.cos(latB) * Math.cos(x)
      const north = u * Math.sin(latA) + v * Math.sin(latB)
      const p: Point = i === count ? b : [(a[0] + Math.atan2(east, forward) / rad + 540) % 360 - 180,
        Math.atan2(north, Math.hypot(east, forward)) / rad]
      const current = locate(p)
      if (p[1] < -62 || p[1] > 78 || !walk(last, current)) {
        // Leave the harbour along the known clear approach before turning.
        if (offshore || count < 5) return [b]
        const along = (t: number): Point => [(a[0] + t * longitudeChange(a, b) + 540) % 360 - 180,
          a[1] + t * (b[1] - a[1])]
        const start = along(1 / count), end = along(1 - 1 / count)
        if (!walk(locate(a), locate(start)) || !walk(locate(end), locate(b))) return [b]
        const highSeas = arc(start, end, true)
        return highSeas.length > 1 ? [start, ...highSeas, b] : [b]
      }
      result.push(p)
      last = current
    }
    return result
  }

  function leg(start: number, end: number): Point[] {
    if (start < 0 || end < 0 || water[start] !== water[end]) return []
    const id = Math.min(start, end) * size + Math.max(start, end)
    const previous = cache.get(id)
    if (previous) return start < end ? previous : [...previous].reverse()
    const track: Point[] = []
    for (const lock of locks) if (start !== lock && end !== lock) water[lock] = 0
    try {
      const corners = trace(start, end)
      if (corners.length) track.push(corners[0]!)
      for (let i = 1; i < corners.length; i++) track.push(...arc(corners[i - 1]!, corners[i]!))
    } finally {
      for (const lock of locks) water[lock] = 2
    }
    if (cache.size >= 1600) cache.delete(cache.keys().next().value!)
    cache.set(id, start < end ? track : [...track].reverse())
    return track
  }

  function trace(start: number, end: number): Point[] {
    if (walk(start, end)) return [point(start), point(end)]
    generation++
    const last = row(end)
    let count = 0
    // A binary heap ordered by distance travelled plus the remaining chord.
    function push(current: number, from: number, distance: number) {
      if (seen[current] === -generation ||
          seen[current] === generation && distance >= cost[current]!) return
      seen[current] = generation
      parent[current] = from
      cost[current] = distance
      const y = row(current)
      const dx = delta(current, end) * cosine[(y + last) >> 1]!, dy = y - last
      const priority = distance + 1.15 * Math.sqrt(dx * dx + dy * dy)
      rank[current] = priority
      let i = count++
      while (i > 0) {
        const up = (i - 1) >> 1
        if (rank[queue[up]!]! <= priority) break
        queue[i] = queue[up]!
        i = up
      }
      queue[i] = current
    }
    function pop() {
      const current = queue[0]!, next = queue[--count]!
      let i = 0
      while (i * 2 + 1 < count) {
        let j = i * 2 + 1
        if (j + 1 < count && rank[queue[j + 1]!]! < rank[queue[j]!]!) j++
        if (rank[next]! <= rank[queue[j]!]!) break
        queue[i] = queue[j]!
        i = j
      }
      queue[i] = next
      return current
    }
    push(start, start, 0)
    while (count) {
      const a = pop()
      if (a === end) break
      if (seen[a] === -generation) continue
      seen[a] = -generation
      const x = a % width, y = row(a), east = cosine[y]!
      const diagonal = Math.sqrt(1 + east * east)
      for (let v = -1; v <= 1; v++) {
        for (let u = -1; u <= 1; u++) {
          const b = cell(x + u, y + v)
          if (water[b] !== water[a]) continue
          push(b, a, cost[a]! + (!v ? east : u ? diagonal : 1))
        }
      }
    }
    if (seen[end] !== generation) return []
    const path = [end]
    for (let a = end; a !== start;) {
      a = parent[a]!
      path.push(a)
    }
    // Eliminate grid stair-steps without taking shortcuts through the coast.
    const corners = [point(start)]
    for (let i = path.length - 1; i > 0;) {
      let next = i - 1
      while (next > 0 && walk(path[i]!, path[next - 1]!)) next--
      corners.push(point(path[next]!))
      i = next
    }
    return corners
  }

  return (route: Sailing) => {
    const { from, to, via } = route
    const points = [from]
    let start = approach(from)
    // The Pacific is an open ocean, so a trans-Pacific leg which
    // already crosses it needs no diversion to a fixed latitude.
    const stops = via.map((name, i) => {
      if (name === 'Pacific') {
        const a = i ? passages[via[i - 1]!] ?? from : from
        const b = i === via.length - 1 ? to : passages[via[i + 1]!] ?? to
        if (Math.abs(a[0] - b[0]) > 220) return undefined
      }
      return passages[name]
    }).filter((p): p is Point => !!p)
    for (const stop of [...stops, to]) {
      const end = approach(stop)
      const segment = leg(start, end)
      if (!segment.length) return []
      for (const p of segment) {
        const last = points.at(-1)!
        if (p[0] !== last[0] || p[1] !== last[1]) points.push(p)
      }
      start = end
    }
    points.push(to)
    return points
  }
}

// Split the line at the antimeridian so the renderer cannot join opposite
// edges of the atlas across Africa. Distance uses short, latitude-scaled legs.
const longitudeChange = (a: Point, b: Point) => (b[0] - a[0] + 540) % 360 - 180

// Opposite directions of a cross-border relationship curve onto opposite
// sides of its chord. The line links country anchors without guessing a road.
export function borderLink(a: Point, b: Point) {
  const x = longitudeChange(a, b), y = b[1] - a[1]
  const scale = Math.max(.25, Math.cos((a[1] + b[1]) * Math.PI / 360))
  const path = [a]
  for (let i = 1; i < 10; i++) {
    const t = i / 10
    const bend = .24 * t * (1 - t)
    path.push([(a[0] + x * t - y / scale * bend + 540) % 360 - 180,
      a[1] + y * t + x * scale * bend])
  }
  path.push(b)
  return path
}

export function chartLines(path: Point[]): Point[][] {
  if (path.length < 2) return []
  let part = [path[0]!]
  const parts = [part]
  for (let i = 1; i < path.length; i++) {
    const a = path[i - 1]!, b = path[i]!
    if (Math.abs(b[0] - a[0]) > 180) {
      const edge = a[0] > 0 ? 180 : -180
      const dx = longitudeChange(a, b)
      const y = dx ? a[1] + (b[1] - a[1]) * (edge - a[0]) / dx : a[1]
      if (edge !== a[0]) part.push([edge, y])
      part = [[-edge, y]]
      parts.push(part)
    }
    const last = part.at(-1)!
    if (b[0] !== last[0] || b[1] !== last[1]) part.push(b)
  }
  return parts.filter(p => p.length >= 2)
}

export function cargoPosition(path: Point[], progress: number) {
  const lengths = path.slice(1).map((b, i) => {
    const a = path[i]!
    return Math.hypot(longitudeChange(a, b) * Math.cos((a[1] + b[1]) * Math.PI / 360), b[1] - a[1])
  })
  let remaining = lengths.reduce((n, d) => n + d, 0) * Math.max(0, Math.min(1, progress))
  for (const [i, length] of lengths.entries()) {
    if (remaining > length && i < lengths.length - 1) { remaining -= length; continue }
    const a = path[i]!, b = path[i + 1]!, t = length ? remaining / length : 0
    const longitude = a[0] + t * longitudeChange(a, b)
    return [(longitude + 540) % 360 - 180, a[1] + (b[1] - a[1]) * t] as Point
  }
  return path[0]
}
