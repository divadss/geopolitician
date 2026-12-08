import { readFile, writeFile } from 'node:fs/promises'

const [input, output = 'web/public/maps/rivers.geojson'] = process.argv.slice(2)
if (!input) throw new Error('Provide the Natural Earth 1:10m rivers and lake centerlines GeoJSON.')

const radians = Math.PI / 180
const earthRadiusKm = 6371.0088

function lengthKm(line) {
  let length = 0
  for (let index = 1; index < line.length; index++) {
    const [lonA, latA] = line[index - 1]
    const [lonB, latB] = line[index]
    const chord = Math.sin((latB - latA) * radians / 2) ** 2 +
      Math.cos(latA * radians) * Math.cos(latB * radians) * Math.sin((lonB - lonA) * radians / 2) ** 2
    length += 2 * earthRadiusKm * Math.asin(Math.sqrt(Math.min(1, chord)))
  }
  return length
}

function roundedLine(line) {
  const points = []
  for (const point of line) {
    const [longitude, latitude] = point.map(value => Number(value.toFixed(5)))
    const last = points.at(-1)
    if (!last || longitude !== last[0] || latitude !== last[1]) points.push([longitude, latitude])
  }
  return points
}

function simplify(line) {
  const kept = new Set([0, line.length - 1])
  const ranges = [[0, line.length - 1]]
  while (ranges.length) {
    const [first, last] = ranges.pop()
    if (last - first < 2) continue
    const [longitude, latitude] = line[first]
    const [lastLongitude, lastLatitude] = line[last]
    const longitudeScale = Math.cos((latitude + lastLatitude) * radians / 2)
    const x = (lastLongitude - longitude) * longitudeScale
    const y = lastLatitude - latitude
    const squaredLength = x * x + y * y
    let furthest = 0.003 ** 2
    let split
    for (let index = first + 1; index < last; index++) {
      const offsetX = (line[index][0] - longitude) * longitudeScale
      const offsetY = line[index][1] - latitude
      const progress = squaredLength ? Math.max(0, Math.min(1, (offsetX * x + offsetY * y) / squaredLength)) : 0
      const separation = (offsetX - progress * x) ** 2 + (offsetY - progress * y) ** 2
      if (separation <= furthest) continue
      furthest = separation
      split = index
    }
    if (split === undefined) continue
    kept.add(split)
    ranges.push([first, split], [split, last])
  }
  return line.filter((_, index) => kept.has(index))
}

// Natural Earth numbers named reaches separately along these main stems.
const joinedReaches = new Map([
  ['Amazon', [2, 10]],
  ['Amur', [72, 93]],
  ['Blue Nile', [73, 85]],
  ['Congo', [37, 41, 43, 45]],
  ['Danube', [25, 38]],
  ['Mekong', [40, 46]],
  ['Mississippi', [3, 156]],
  ['Nile', [4, 5, 6, 9, 14, 16, 17, 19]],
  ['Ob', [24, 114]],
  ['Rhine', [105, 140, 150]],
  ['Yangtze', [1, 11, 13, 15, 18]],
  ['Yellow River', [66, 95]],
].flatMap(([name, numbers]) => numbers.map(number => [number, name])))
const { features } = JSON.parse(await readFile(input, 'utf8'))
const rivers = new Map()
for (const { properties, geometry } of features) {
  const { featurecla, rivernum, name, name_en: englishName } = properties
  const stem = joinedReaches.get(rivernum)
  const label = stem ?? (englishName || name)
  if (!label || !geometry) continue
  const key = stem ?? (rivernum + ':' + label)
  const lines = geometry.type === 'LineString' ? [geometry.coordinates] : geometry.coordinates
  const river = rivers.get(key) ?? { name: label, length: 0, lines: [] }
  for (const line of lines) {
    river.length += lengthKm(line)
    if (featurecla === 'River') {
      const coordinates = roundedLine(simplify(line))
      if (coordinates.length >= 2) river.lines.push(coordinates)
    }
  }
  rivers.set(key, river)
}

const selected = [...rivers.entries()].filter(([, river]) => river.lines.length)
  .sort(([a, first], [b, second]) => second.length - first.length || a.localeCompare(b, 'en')).slice(0, 500)
if (selected.length !== 500) throw new Error('The input has fewer than 500 named rivers.')

const ranked = selected.map(([, { name, length, lines }], index) => ({
  type: 'Feature',
  properties: { name, rank: index + 1, lengthKm: Math.round(length) },
  geometry: lines.length === 1
    ? { type: 'LineString', coordinates: lines[0] }
    : { type: 'MultiLineString', coordinates: lines },
}))
await writeFile(output, JSON.stringify({ type: 'FeatureCollection', features: ranked }) + '\n')
console.log('Prepared ' + ranked.length + ' rivers by mapped length.')
