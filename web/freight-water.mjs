// Make a small chart from the same coastlines as the map. Only the optional
// freight worker imports the result. Ship polygons and map tiles stay out of it.
export function shippingWater(features, scale = 4) {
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
