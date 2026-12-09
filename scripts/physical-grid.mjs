export function grid(image) {
  const [west, south, east, north] = image.getBoundingBox()
  const width = image.getWidth()
  const height = image.getHeight()
  const dx = (east - west) / width
  const dy = (north - south) / height
  const x = degrees => (degrees - west) / dx
  const y = degrees => (north - degrees) / dy
  return {
    x, y, width, height,
    longitude: column => west + (column + 0.5) * dx,
    latitude: row => north - (row + 0.5) * dy,
    index: (longitude, latitude) => Math.min(height - 1, Math.max(0, Math.floor(y(latitude)))) * width +
      Math.min(width - 1, Math.max(0, Math.floor(x(longitude)))),
  }
}

export function* rowSpans(geometry, raster) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  for (const polygon of polygons) {
    const bounds = polygon.map(ring => ring.reduce(([low, high], [, y]) =>
      [Math.min(low, y), Math.max(high, y)], [90, -90]))
    const first = Math.max(0, Math.ceil(raster.y(bounds[0][1]) - 0.5))
    const last = Math.min(raster.height - 1, Math.floor(raster.y(bounds[0][0]) - 0.5))
    for (let row = first; row <= last; row++) {
      const latitude = raster.latitude(row)
      const crossings = []
      for (const [index, ring] of polygon.entries()) {
        const [low, high] = bounds[index]
        if (latitude < low || latitude >= high) continue
        for (let i = 1; i < ring.length; i++) {
          const [x0, y0] = ring[i - 1]
          const [x1, y1] = ring[i]
          if ((y0 > latitude) !== (y1 > latitude))
            crossings.push(x0 + (latitude - y0) * (x1 - x0) / (y1 - y0))
        }
      }
      crossings.sort((a, b) => a - b)
      for (let i = 0; i + 1 < crossings.length; i += 2) {
        const start = Math.max(0, Math.ceil(raster.x(crossings[i]) - 0.5))
        const stop = Math.min(raster.width - 1, Math.ceil(raster.x(crossings[i + 1]) - 0.5) - 1)
        if (start <= stop) yield { row, start, stop }
      }
    }
  }
}

export function cellsInside(geometry, raster, visit) {
  for (const { row, start, stop } of rowSpans(geometry, raster)) {
    const weight = Math.cos(raster.latitude(row) * Math.PI / 180)
    for (let column = start; column <= stop; column++) visit(row * raster.width + column, weight)
  }
}

export function regionalShares(geometry, raster, position, labels, fractions) {
  const totals = new Float64Array(labels.length)
  let samples = 0
  let total = 0
  function accumulate(index, weight) {
    let contributed = false
    for (const [category, share] of fractions(index)) {
      totals[category] += share * weight
      total += share * weight
      contributed = true
    }
    if (contributed) samples++
  }

  cellsInside(geometry, raster, accumulate)
  const areaSample = samples > 0
  if (!areaSample) {
    const centre = raster.index(position.longitude, position.latitude)
    const row = Math.floor(centre / raster.width)
    const column = centre % raster.width
    const candidates = [[centre, 0]]
    for (let dy = -2; dy <= 2; dy++) {
      if (row + dy < 0 || row + dy >= raster.height) continue
      for (let dx = -2; dx <= 2; dx++) {
        if (dx === 0 && dy === 0) continue
        const wrappedColumn = (column + dx + raster.width) % raster.width
        candidates.push([(row + dy) * raster.width + wrappedColumn, dx * dx + dy * dy])
      }
    }
    for (const [index] of candidates.sort((a, b) => a[1] - b[1])) {
      accumulate(index, 1)
      if (samples > 0) break
    }
  }
  if (total === 0) return null

  const shares = Object.fromEntries(labels.flatMap((name, category) =>
    totals[category] ? [[name, Math.round(totals[category] / total * 10000) / 10000]] : []))
  return { shares, quality: areaSample ? 'Area-weighted grid' : 'Nearby grid cell', samples }
}
