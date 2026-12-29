import { expect, test } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { shippingWater } from '../freight-water.mjs'
import { borderLink, chartLines, cargoPosition, shippingCourses } from '../src/freight-course.ts'

test('freight follows its booked passages and avoids continental shortcuts', () => {
  const coasts = ['countries', 'neutral'].flatMap(name =>
    JSON.parse(readFileSync(new URL('../public/maps/' + name + '.geojson', import.meta.url))).features)
  const sail = shippingCourses(shippingWater(coasts))
  const from = [4.1, 51.95], to = [121.55, 31.32]
  const via = ['Gibraltar', 'Suez', 'Bab-el-Mandeb', 'Malacca']
  const direct = sail({ from, to, via })
  const cape = sail({ from, to, via: ['Cape of Good Hope', 'Malacca'] })
  expect(direct[0]).toEqual(from)
  expect(direct.at(-1)).toEqual(to)
  expect(direct.some(([x, y]) => Math.abs(x - 32.35) < .3 && Math.abs(y - 30.6) < .3)).toBe(true)
  expect(Math.min(...direct.map(p => p[1]))).toBeGreaterThan(-5)
  expect(Math.min(...cape.map(p => p[1]))).toBeLessThan(-35)
  expect(cape.some(([x, y]) => Math.abs(x - 32.35) < .3 && Math.abs(y - 30.6) < .3)).toBe(false)
  expect(sail({ from: to, to: from, via: [...via].reverse() })).toEqual([...direct].reverse())
  // No named passage within the basin, but the coastline still forces a detour.
  const arabia = sail({ from: [72.8, 18.9], to: [80.3, 13.1], via: [] })
  expect(Math.min(...arabia.map(p => p[1]))).toBeLessThan(9)
  const pacific = sail({ from: [139.8, 35.5], to: [-118.2, 33.7], via: ['Pacific'] })
  expect(chartLines(pacific).length).toBeGreaterThan(1)
  expect(Math.max(...pacific.map(p => p[1]))).toBeGreaterThan(40)
  expect(Math.min(...pacific.map(p => p[1]))).toBeGreaterThan(33)
  expect(sail({ from: [-118.2, 33.7], to: [139.8, 35.5], via: ['Pacific'] })).toEqual([...pacific].reverse())
  for (const part of chartLines(pacific))
    for (let i = 1; i < part.length; i++) expect(Math.abs(part[i][0] - part[i - 1][0])).toBeLessThan(180)
})

test('in-transit positions use distance and the short crossing of the date line', () => {
  const path = [[170, 10], [179, 10], [-170, 10]]
  expect(chartLines(path)).toEqual([[[170, 10], [179, 10], [180, 10]], [[-180, 10], [-170, 10]]])
  expect(cargoPosition(path, 0)).toEqual(path[0])
  expect(cargoPosition(path, .25)).toEqual([175, 10])
  expect(cargoPosition(path, .75)).toEqual([-175, 10])
  expect(cargoPosition(path, 1)).toEqual(path[2])
  expect(chartLines([])).toEqual([])
})

test('opposing inland deliveries stay separable and their endpoints do not move', () => {
  const a = [10, 52], b = [15, 52]
  const outgoing = borderLink(a, b), incoming = borderLink(b, a)
  expect(outgoing[0]).toEqual(a)
  expect(outgoing.at(-1)).toEqual(b)
  expect(outgoing[5][1]).toBeGreaterThan(52)
  expect(incoming[5][1]).toBeLessThan(52)
  const crossing = borderLink([178, 60], [-179, 60])
  expect(crossing.every(([x]) => Math.abs(x) > 177)).toBe(true)
})
