import { readFileSync, writeFileSync } from 'node:fs'
import { pathToFileURL } from 'node:url'

import { neighborsOf } from './atlas-topology.mjs'

function candidate(hue, saturation, lightness) {
  const amplitude = saturation * Math.min(lightness, 1 - lightness)
  const rgb = [0, 8, 4].map(channel => {
    const shade = (channel + hue / 30) % 12
    return Math.round(255 * (lightness - amplitude * Math.max(-1, Math.min(shade - 3, 9 - shade, 1))))
  })
  const [r, g, b] = rgb.map(value => value / 255).map(value => value > 0.04045
    ? ((value + 0.055) / 1.055) ** 2.4 : value / 12.92)
  const l = Math.cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b)
  const m = Math.cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b)
  const s = Math.cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b)
  return {
    hex: '#' + rgb.map(value => value.toString(16).padStart(2, '0')).join(''),
    hue, luminance: 0.2126 * r + 0.7152 * g + 0.0722 * b,
    coordinates: [0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s,
      1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s,
      0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s],
  }
}

function contrast(a, b) {
  return Math.hypot(...a.coordinates.map((value, index) => value - b.coordinates[index]))
}

export function colorizeCountries(file, preserveExisting = false) {
  const data = JSON.parse(readFileSync(file, 'utf8'))
  const neighbors = neighborsOf(data.features)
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
  for (const [index, id] of ids.entries()) {
    if (retained.has(id)) continue
    const preferred = (index * 137.508) % 360
    const adjacent = [...neighbors.get(id)].map(neighbor => colors.get(neighbor)).filter(Boolean)
    let best
    let bestScore = -Infinity
    for (const color of free.values()) {
      const hueDistance = Math.abs(color.hue - preferred)
      const score = Math.min(0.45, ...adjacent.map(other => contrast(color, other))) - Math.min(hueDistance, 360 - hueDistance) / 40_000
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
    const adjacent = [...neighbors.get(id)].map(neighbor => colors.get(neighbor))
    if (!adjacent.length || retained.has(id)) continue
    const current = colors.get(id)
    const minimum = color => Math.min(...adjacent.map(other => contrast(color, other)))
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
