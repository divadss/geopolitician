// Narrow channels can disappear between two samples of the atlas.
const channels = [
  [[32.3, 31.7], [32.35, 30.6], [32.55, 29.9], [33.7, 27.5]],
  [[-79.95, 9.55], [-79.8, 9.16], [-79.55, 8.7], [-79.3, 8.1]],
  [[-6.2, 35.95], [-5.45, 35.95], [-4.7, 36.2]],
  [[10.5, 57.8], [11, 55.35], [10.85, 54.65], [12.4, 54.5], [13.5, 54.8], [14, 55.1]],
  [[25.5, 39.5], [26.2, 40], [26.8, 40.4], [28.2, 40.7], [29.05, 40.95], [29.15, 41.3], [29.5, 42]],
  [[99, 4], [101.4, 2.45], [103.6, 1.15], [104.4, 1.2], [105, 2]],
  [[42.5, 13.8], [43.3, 12.6], [43.55, 12.4], [45, 12]],
  [[55, 26.2], [56.4, 26.55], [57, 26.3], [57.2, 25.5]],
  [[105, -7], [105.65, -5.9], [106.3, -5.35]],
  [[1, 50.55], [1.5, 51], [2, 51.45]],
  [[15.8, 38.4], [15.57, 38.15], [15.7, 37.7]],
  [[23.4, 59.3], [24.7, 59.7], [26.7, 59.8], [28.2, 60.1], [29.8, 59.95]],
  // Seagoing approaches to inland ports along large navigable rivers.
  [[-73.55, 45.52], [-73.18, 46.05], [-71.2, 46.82], [-69.8, 47.8], [-67.8, 48.6], [-64.4, 49.3]],
  [[86.6, 67.48], [86.35, 69.35], [83.3, 70.1], [82.5, 71.9], [80, 73.8], [78, 74]],
  [[72.6, 66.7], [74.6, 68.2], [73.4, 70.6], [73.2, 71.8], [73.6, 73.1], [74, 74]],
  [[40.5, 64.5], [39.2, 65.15], [37.4, 66], [40.3, 66.4], [42.6, 67.4], [43.5, 68.4]],
]

// Rasterize the same coastlines for the shipping worker and the coarser
// simulation chart. Ship polygons and map tiles stay out of the simulation.
function coastlines(features, scale) {
  const width = 360 * scale, height = 140 * scale
  const grid = new Uint8Array(width * height)
  for (const { geometry } of features) {
    const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
    for (const polygon of polygons) {
      const rows = new Map()
      for (const ring of polygon) {
        for (let i = 1; i < ring.length; i++) {
          const [a, b] = ring[i - 1], [c, d] = ring[i]
          const top = Math.min(height, Math.ceil((Math.max(b, d) + 62) * scale - .5))
          for (let y = Math.max(0, Math.ceil((Math.min(b, d) + 62) * scale - .5)); y < top; y++) {
            const t = ((y + .5) / scale - 62 - b) / (d - b)
            const x = Math.ceil((a + (c - a) * t + 180) * scale - .5)
            if (!rows.has(y)) rows.set(y, [])
            rows.get(y).push(x)
          }
        }
      }
      for (const [y, edges] of rows) {
        edges.sort((a, b) => a - b)
        for (let k = 1; k < edges.length; k += 2)
          grid.fill(1, y * width + Math.max(0, edges[k - 1]), y * width + Math.min(width, edges[k]))
      }
    }
  }
  const locate = ([x, y]) => [Math.floor((x + 180) * scale), Math.floor((y + 62) * scale)]
  for (const channel of channels) {
    for (let i = 1; i < channel.length; i++) {
      const [x, y] = locate(channel[i - 1]), [u, v] = locate(channel[i])
      const steps = Math.max(1, Math.abs(x - u), Math.abs(y - v))
      for (let j = 0; j <= steps; j++) {
        const t = j / steps
        grid[Math.round(y + (v - y) * t) * width + Math.round(x + (u - x) * t)] = 0
      }
    }
  }
  return grid
}

// One degree per cell. Keep north at the top, just like the atlas.
export function shippingChart(features) {
  const grid = coastlines(features, 1)
  const cell = (x, y) => (y + 62) * 360 + (x + 180) % 360
  // Only actual bookings may join the two sides of an isthmus.
  for (const x of [-81, -80, -79, -78]) grid[cell(x, 9)] = 1
  grid[cell(32, 30)] = 1
  // At this resolution diagonally touching cells would let a vessel
  // cross the Isthmus of Kra instead of rounding the Malay Peninsula.
  for (const [x, y] of [[99, 10], [99, 9], [100, 7], [103, 3]]) grid[cell(x, y)] = 1
  // Inland lakes must not trap a port seeking its nearest sea approach.
  const queue = []
  function add(i) {
    if (grid[i] !== 0) return
    grid[i] = 2
    queue.push(i)
  }
  add(cell(-25, 30))
  add(cell(51, 41))
  for (const i of queue) {
    const x = i % 360, y = Math.floor(i / 360)
    for (let v = y - 1; v <= y + 1; v++)
      for (let u = x - 1; u <= x + 1; u++)
        add(v * 360 + (u + 360) % 360)
  }
  const rows = []
  for (let y = 139; y >= 0; y--) {
    let line = ''
    for (let x = 0; x < 360; x++) line += grid[y * 360 + x] === 2 ? '.' : '#'
    rows.push(line)
  }
  return rows.join('\n') + '\n'
}

export function shippingWater(features, scale = 4) {
  const grid = coastlines(features, scale)
  // Alternate water and land, two bytes per run. Long uninterrupted bands
  // are split using an empty opposite run.
  const bytes = []
  function emit(count) {
    while (count > 65535) { bytes.push(255, 255, 0, 0); count -= 65535 }
    bytes.push(count & 255, count >> 8)
  }
  let prev = 0, start = 0
  for (let i = 0; i < grid.length; i++) {
    if (grid[i] === prev) continue
    emit(i - start)
    start = i
    prev = grid[i]
  }
  emit(grid.length - start)
  return { scale, runs: Buffer.from(bytes).toString('base64') }
}
