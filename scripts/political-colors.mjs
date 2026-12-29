import { readFileSync, writeFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

import { neighborsOf } from './atlas-topology.mjs'
import { politicalRgb } from '../web/src/political-palette.ts'

// Compare outline vertices in Earth-centred coordinates so nearby islands
// and opposite sides of the date line work like any other pair of coasts.
export function nearbyCountries(features) {
  const nearby = new Map(features.map(f => [f.properties.id, new Set()]))
  const cells = new Map()
  const radius = 2 * 6371 * Math.sin(600 / (2 * 6371)) // chord for a 600 km arc
  for (const { properties: { id }, geometry } of features) {
    const close = nearby.get(id)
    const points = geometry.coordinates.flat(geometry.type === 'Polygon' ? 1 : 2)
    for (const [lon, lat] of points) {
      const phi = lat * Math.PI / 180, lambda = lon * Math.PI / 180
      const r = 6371 * Math.cos(phi)
      const x = r * Math.cos(lambda), y = r * Math.sin(lambda), z = 6371 * Math.sin(phi)
      const [i, j, k] = [x, y, z].map(v => Math.floor(v / radius))
      for (let a = i - 1; a <= i + 1; a++) for (let b = j - 1; b <= j + 1; b++) for (let c = k - 1; c <= k + 1; c++) {
        for (const p of cells.get([a, b, c].join()) ?? []) {
          if (p.id === id || close.has(p.id)) continue
          if ((x - p.x) ** 2 + (y - p.y) ** 2 + (z - p.z) ** 2 > radius ** 2) continue
          close.add(p.id)
          nearby.get(p.id).add(id)
        }
      }
      const key = [i, j, k].join()
      if (!cells.has(key)) cells.set(key, [])
      cells.get(key).push({ id, x, y, z })
    }
  }
  return nearby
}

function linear(value) {
  const v = value / 255
  return v > 0.04045 ? ((v + 0.055) / 1.055) ** 2.4 : v / 12.92
}

function candidate(hue, saturation, lightness) {
  const amplitude = saturation * Math.min(lightness, 1 - lightness)
  const rgb = [0, 8, 4].map(channel => {
    const shade = (channel + hue / 30) % 12
    return Math.round(255 * (lightness - amplitude * Math.max(-1, Math.min(shade - 3, 9 - shade, 1))))
  })
  const hex = '#' + rgb.map(value => value.toString(16).padStart(2, '0')).join('')
  const [r, g, b] = rgb.map(linear)
  return { hex, hue, luminance: 0.2126 * r + 0.7152 * g + 0.0722 * b, coordinates: displayLab(hex) }
}

export function displayLab(hex) {
  const [r, g, b] = politicalRgb(hex).map(linear)
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
  const m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
  const s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
  return [0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
    1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
    0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s]
}

function contrast(a, b) {
  const x = a.coordinates, y = b.coordinates
  return Math.sqrt((x[0] - y[0]) ** 2 + (x[1] - y[1]) ** 2 + (x[2] - y[2]) ** 2)
}

export function colorizeCountries(file, preserveExisting = false) {
  const data = JSON.parse(readFileSync(file, 'utf8'))
  const neighbors = neighborsOf(data.features)
  const nearby = nearbyCountries(data.features)
  const ids = [...neighbors.keys()].sort((a, b) => neighbors.get(b).size - neighbors.get(a).size || a.localeCompare(b))
  const colors = new Map()
  const palette = [0.4, 0.48, 0.56, 0.64].flatMap(lightness => [0.43, 0.61, 0.74].flatMap(saturation =>
    Array.from({ length: 60 }, (_, step) => candidate(step * 6, saturation, lightness))))
  const free = new Map(palette.map(color => [color.hex, color]))
  const retained = new Set()
  if (preserveExisting) {
    for (const { properties: { id, color } } of data.features) {
      if (!color) continue
      const candidate = free.get(color)
      if (!candidate) throw new Error('Invalid or duplicate existing political color for ' + id)
      colors.set(id, candidate)
      retained.add(id)
      free.delete(color)
    }
    // At this luminance a new fill has at least 3:1 contrast against the political ocean.
    for (const [hex, color] of free) {
      if (color.luminance < 0.15) free.delete(hex)
    }
  }
  // Give land borders priority, but keep a visible difference across water
  // and avoid nearly identical shades elsewhere on the world map.
  function separation(id) {
    const others = [...colors].filter(([other]) => other !== id).map(([other, color]) => ({
      color, weight: neighbors.get(id).has(other) ? 1 : nearby.get(id).has(other) ? 1.5 : 8,
    }))
    return color => {
      let minimum = 0.18
      for (const other of others) minimum = Math.min(minimum, other.weight * contrast(color, other.color))
      return minimum
    }
  }
  for (const [index, id] of ids.entries()) {
    if (retained.has(id)) continue
    const preferred = (index * 137.508) % 360
    const minimum = separation(id)
    let best
    let bestScore = -Infinity
    for (const color of free.values()) {
      const hueDistance = Math.abs(color.hue - preferred)
      const score = minimum(color) - Math.min(hueDistance, 360 - hueDistance) / 10_000
      if (score > bestScore) {
        bestScore = score
        best = color
      }
    }
    if (!best) throw new Error('Insufficient distinct atlas colors.')
    colors.set(id, best)
    free.delete(best.hex)
  }
  for (const id of ids) {
    if (retained.has(id)) continue
    const current = colors.get(id)
    const minimum = separation(id)
    let best = current
    let bestScore = minimum(current)
    for (const color of free.values()) {
      const score = minimum(color)
      if (score > bestScore + 0.005) {
        best = color
        bestScore = score
      }
    }
    if (best !== current) {
      colors.set(id, best)
      free.delete(best.hex)
      free.set(current.hex, current)
    }
  }
  for (const feature of data.features) feature.properties.color = colors.get(feature.properties.id).hex
  writeFileSync(file, JSON.stringify(data) + '\n')
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  colorizeCountries(process.argv[2] ?? 'web/public/maps/countries.geojson')
}
