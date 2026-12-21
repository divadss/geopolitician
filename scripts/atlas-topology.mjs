function arcIds(arcs) {
  return arcs.flat(Infinity).map(index => index < 0 ? ~index : index)
}

export function ringContains(ring, longitude, latitude) {
  let contained = false
  for (let index = 1; index < ring.length; index++) {
    const [x, y] = ring[index]
    const [previousX, previousY] = ring[index - 1]
    if ((y > latitude) !== (previousY > latitude) &&
        longitude < x + (previousX - x) * (latitude - y) / (previousY - y)) contained = !contained
  }
  return contained
}

export function validateBoundary(countryShapes, units) {
  const arcCounts = new Map(countryShapes.map(shape => [shape.properties.countryId, new Map()]))
  for (const unit of units) {
    const counts = arcCounts.get(unit.properties.countryId)
    for (const arc of arcIds(unit.arcs)) counts.set(arc, (counts.get(arc) ?? 0) + 1)
  }

  for (const shape of countryShapes) {
    const counts = arcCounts.get(shape.properties.countryId)
    const exterior = new Set([...counts].filter(([, count]) => count === 1).map(([arc]) => arc))
    const outline = new Set(arcIds(shape.arcs))
    if (outline.size !== exterior.size || [...outline].some(arc => !exterior.has(arc))) {
      throw new Error('Subdivision edges do not match the outline of ' + shape.properties.countryId)
    }
  }
}

function* edgeKeys(geometry) {
  const polygons = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  for (const polygon of polygons) {
    for (const ring of polygon) {
      for (let index = 1; index < ring.length; index++) {
        const a = ring[index - 1].join()
        const b = ring[index].join()
        if (a !== b) yield a < b ? a + '/' + b : b + '/' + a
      }
    }
  }
}

export function neighborsOf(features, lengths) {
  const neighbors = new Map(features.map(feature => [feature.properties.id, new Set()]))
  const owners = new Map()
  for (const { properties: { id }, geometry } of features) {
    for (const edge of edgeKeys(geometry)) {
      const other = owners.get(edge)
      if (other && other !== id) {
        neighbors.get(id).add(other)
        neighbors.get(other).add(id)
        if (lengths) {
          const key = [other, id].sort().join('/')
          const [[x, y], [u, v]] = edge.split('/').map(p => p.split(',').map(d => Number(d) * Math.PI / 180))
          const h = Math.sin((v - y) / 2) ** 2 + Math.cos(y) * Math.cos(v) * Math.sin((u - x) / 2) ** 2
          lengths.set(key, (lengths.get(key) ?? 0) + 12742 * Math.asin(Math.sqrt(Math.min(1, h))))
        }
      } else owners.set(edge, id)
    }
  }
  return neighbors
}

export function exteriorEdges(features) {
  const edges = new Set()
  for (const { geometry } of features) {
    for (const edge of edgeKeys(geometry)) {
      if (edges.has(edge)) edges.delete(edge)
      else edges.add(edge)
    }
  }
  return edges
}
