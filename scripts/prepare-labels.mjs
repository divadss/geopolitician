import { readFile, writeFile } from 'node:fs/promises'
import path from 'node:path'
import { czechName } from '../web/src/observer/region-codes.ts'
import { czechPlaces, czechRegions } from '../web/src/observer/place-labels.ts'

const [directory, base] = process.argv.slice(2)
const check = base === '--check'
const baseDirectory = check ? directory : base
if (!directory) throw new Error('Provide the directory containing countries.geojson and regions.geojson.')

const worldWidth = 512
const maxLatitude = 85.05112878
const angles = [0, -20, 20, -40, 40, -62, 62, -82, 82]
const resolution = 25
const shortCountryNames = new Map([['USA', 'United States'], ['CHN', 'China'], ['COD', 'DR Congo']])
const shortCzechNames = new Map([['COD', 'DR Kongo'], ['COG', 'Kongo']])

function mercator([longitude, latitude]) {
  const phi = Math.max(-maxLatitude, Math.min(maxLatitude, latitude)) * Math.PI / 180
  return [longitude / 360 * worldWidth, -Math.asinh(Math.tan(phi)) / (2 * Math.PI) * worldWidth]
}

function geographic([x, y]) {
  return [x * 360 / worldWidth, Math.atan(Math.sinh(-y * 2 * Math.PI / worldWidth)) * 180 / Math.PI]
}

function signedArea(ring) {
  let area = 0
  for (let index = 1; index < ring.length; index++) {
    const [x, y] = ring[index]
    const [previousX, previousY] = ring[index - 1]
    area += previousX * y - x * previousY
  }
  return area / 2
}

function labelWidth(name, tracking) {
  const letters = Array.from(name.normalize('NFD').replace(/\p{M}/gu, ''))
  const width = letters.reduce((total, character) => total + glyphWidth(character), 0)
  return width + Math.max(0, letters.length - 1) * tracking + 0.7
}

function glyphWidth(character) {
  if (/[ ilI.,'’!|]/.test(character)) return 0.34
  if (/[mwMW@]/.test(character)) return 0.96
  if (/\p{Lu}/u.test(character)) return 0.78
  if (/\p{Script=Han}|\p{Script=Hangul}|\p{Script=Hiragana}|\p{Script=Katakana}/u.test(character)) return 1.04
  return 0.65
}

function rotate([x, y], cosine, sine) {
  return [x * cosine - y * sine, x * sine + y * cosine]
}

function spansAt(rings, y) {
  const crossings = []
  for (const ring of rings) {
    for (let index = 1; index < ring.length; index++) {
      const [x1, y1] = ring[index - 1]
      const [x2, y2] = ring[index]
      if ((y1 > y) !== (y2 > y)) crossings.push(x1 + (x2 - x1) * (y - y1) / (y2 - y1))
    }
  }
  crossings.sort((a, b) => a - b)
  const intervals = []
  for (let index = 1; index < crossings.length; index += 2) {
    intervals.push([crossings[index - 1], crossings[index]])
  }
  return intervals
}

function overlap(left, right) {
  const shared = []
  let first = 0
  let second = 0
  while (first < left.length && second < right.length) {
    const [a, b] = left[first]
    const [c, d] = right[second]
    if (Math.max(a, c) < Math.min(b, d)) shared.push([Math.max(a, c), Math.min(b, d)])
    if (b < d) first++
    else second++
  }
  return shared
}

function largestCandidate(rings, width, height, candidates) {
  let minY = Infinity
  let maxY = -Infinity
  for (const [, y] of rings[0]) {
    minY = Math.min(minY, y)
    maxY = Math.max(maxY, y)
  }
  const spacing = (maxY - minY) / resolution
  const scans = Array.from({ length: resolution }, (_, index) => spansAt(rings, minY + (index + 0.5) * spacing))

  for (let first = 0; first < scans.length; first++) {
    let common = scans[first]
    for (let last = first + 1; last < scans.length && common.length; last++) {
      common = overlap(common, scans[last])
      const availableHeight = (last - first) * spacing
      for (const [left, right] of common) {
        const size = Math.min((right - left) / width, availableHeight / height)
        if (size <= 0 || (candidates.length === 4 && size <= candidates[3].size)) continue
        candidates.push({ x: (left + right) / 2, y: minY + (first + last + 1) * spacing / 2, size })
        candidates.sort((a, b) => b.size - a.size)
        if (candidates.length > 4) candidates.pop()
      }
    }
  }
}

function touchesBox([x1, y1], [x2, y2], left, top, right, bottom) {
  if (Math.max(x1, x2) < left || Math.min(x1, x2) > right ||
      Math.max(y1, y2) < top || Math.min(y1, y2) > bottom) return false
  let entry = 0
  let exit = 1
  for (const [start, end, lower, upper] of [[x1, x2, left, right], [y1, y2, top, bottom]]) {
    const difference = end - start
    if (difference === 0) continue
    const a = (lower - start) / difference
    const b = (upper - start) / difference
    entry = Math.max(entry, Math.min(a, b))
    exit = Math.min(exit, Math.max(a, b))
  }
  return entry <= exit
}

function fits(rings, { x, y }, size, width, height) {
  if (!spansAt(rings, y).some(([left, right]) => x > left && x < right)) return false
  const halfWidth = size * width / 2
  const halfHeight = size * height / 2
  for (const ring of rings) {
    for (let index = 1; index < ring.length; index++) {
      if (touchesBox(ring[index - 1], ring[index], x - halfWidth, y - halfHeight, x + halfWidth, y + halfHeight)) return false
    }
  }
  return true
}

function fitPolygon(polygon, width, height, best) {
  for (const angle of angles) {
    const radians = angle * Math.PI / 180
    const cosine = Math.cos(radians)
    const sine = Math.sin(radians)
    const rings = polygon.map(ring => ring.map(point => rotate(point, cosine, -sine)))
    const candidates = []
    largestCandidate(rings, width, height, candidates)
    const anglePreference = 1 / (1 + 1.35 * (angle / 82) ** 2)
    for (const candidate of candidates) {
      // The scans propose a size. Segment checks also account for bends or holes between scans.
      for (const fraction of [0.94, 0.82, 0.7, 0.55, 0.4]) {
        const size = candidate.size * fraction
        const score = size * anglePreference
        if (best && score <= best.score) break
        if (!fits(rings, candidate, size, width, height)) continue
        const center = geographic(rotate([candidate.x, candidate.y], cosine, sine))
        best = { center, angle, size, score }
        break
      }
    }
  }
  return best
}

function layoutVariants(name, measure) {
  const width = measure(name)
  const variants = [{ text: name, width, height: 1.45, preference: 1 }]
  const words = name.split(' ')
  let split
  for (let index = 1; index < words.length; index++) {
    const first = words.slice(0, index).join(' ')
    const second = words.slice(index).join(' ')
    if (first.length < 3 || second.length < 3) continue
    const width = Math.max(measure(first), measure(second))
    if (!split || width < split.width) {
      split = { text: first + '\n' + second, width, height: 2.57, preference: 0.9 }
    }
  }
  if (split) variants.push(split)
  return variants
}

function label({ properties, geometry }, national, localized) {
  const { id, name } = properties
  const displayName = localized ?? (national ? shortCountryNames.get(id) : undefined) ?? name
  const measure = text => labelWidth(national ? text.toLocaleUpperCase('en') : text, national ? 0.19 : 0.06)
  const source = geometry.type === 'Polygon' ? [geometry.coordinates] : geometry.coordinates
  const parts = source.map(polygon => polygon.map(ring => ring.map(mercator)))
    .map(polygon => ({ polygon, area: Math.abs(signedArea(polygon[0])) }))
    .sort((a, b) => b.area - a.area)
  let best
  for (const { text, width, height, preference } of layoutVariants(displayName, measure)) {
    let placement
    for (const { polygon, area } of parts) {
      if (placement && area < placement.score ** 2 * width * height) break
      placement = fitPolygon(polygon, width, height, placement)
    }
    if (!placement) continue
    const score = placement.score * preference
    if (!best || score > best.score) best = { ...placement, text, score }
  }
  if (!best) throw new Error('No interior label placement found for ' + id)

  return {
    type: 'Feature',
    properties: { id, name, text: best.text, angle: best.angle, size: Number(best.size.toPrecision(6)) },
    geometry: { type: 'Point', coordinates: best.center.map(value => Number(value.toFixed(7))) },
  }
}

// A boundary can change without a name change. Validate the entire rotated
// rectangle, including every hole in the polygon, before reusing a placement.
function fitsFeature(feature, point, national) {
  const { angle, size, text } = point.properties
  const lines = text.split('\n')
  const width = Math.max(...lines.map(line => labelWidth(national ? line.toUpperCase() : line, national ? 0.19 : 0.06)))
  const height = 1.45 + (lines.length - 1) * 1.12
  const radians = -angle * Math.PI / 180
  const cosine = Math.cos(radians)
  const sine = Math.sin(radians)
  const project = p => rotate(mercator(p), cosine, sine)
  const [x, y] = project(point.geometry.coordinates)
  const { type, coordinates } = feature.geometry
  return (type === 'Polygon' ? [coordinates] : coordinates).some(polygon =>
    fits(polygon.map(ring => ring.map(project)), { x, y }, size, width, height))
}

const layers = [['countries', 'country-labels', true], ['regions', 'region-labels', false]]
const neutral = await readFile(path.join(directory, 'neutral.geojson'), 'utf8').catch(error => {
  if (error.code !== 'ENOENT') throw error
})
if (neutral && JSON.parse(neutral).features.every(feature => feature.properties.id)) {
  layers.push(['neutral', 'territory-labels', false])
}
for (const [input, output, national] of layers) {
  const { features } = JSON.parse(await readFile(path.join(directory, input + '.geojson'), 'utf8'))
  const prior = baseDirectory ? await readFile(path.join(baseDirectory, output + '.geojson'), 'utf8').catch(error => {
    if (error.code !== 'ENOENT') throw error
  }) : undefined
  const cached = prior ? JSON.parse(prior).features : []
  const byId = new Map(cached.map(feature => [feature.properties.id, feature]))
  const labels = features.map(feature => {
    const previous = byId.get(feature.properties.id)
    return previous?.properties.name === feature.properties.name && fitsFeature(feature, previous, national)
      ? previous : label(feature, national)
  })
  async function save(file, points) {
    for (const [i, point] of points.entries()) {
      if (!fitsFeature(features[i], point, national)) throw new Error('Invalid placement: ' + file + ' ' + point.properties.id)
    }
    const target = path.join(directory, file + '.geojson')
    const collection = { type: 'FeatureCollection', features: points }
    if (check) {
      const current = JSON.parse(await readFile(target, 'utf8'))
      if (JSON.stringify(current) !== JSON.stringify(collection)) throw new Error('Rebuild stale map labels: ' + file)
    } else await writeFile(target, JSON.stringify(collection) + '\n')
    console.log('Verified ' + features.length + ' ' + file + ' inside their boundaries.')
  }
  await save(output, labels)
  if (input === 'neutral' || !neutral) continue
  const czech = features.map((feature, i) => {
    const { id, name } = feature.properties
    const translated = national ? shortCzechNames.get(id) ?? czechName(id) : czechRegions[id] ?? czechPlaces[name]
    return translated && translated !== labels[i].properties.text.replaceAll('\n', ' ')
      ? label(feature, national, translated) : labels[i]
  })
  await save(output + '.cs', czech)
}
