import { expect, test } from '@playwright/test'
import { readFileSync } from 'node:fs'
import { shippingChart, shippingWater } from '../freight-water.mjs'
import { drawFreight } from '../src/freight-drawing.ts'
import { laneId, neighbors, pipeSections, ranked, sampleLanes } from '../src/freight-lanes.ts'
import { borderLink, chartLines, cargoPosition, shippingCourses } from '../src/freight-course.ts'

test('freight follows its booked passages and avoids continental shortcuts', () => {
  const coasts = ['countries', 'neutral'].flatMap(name =>
    JSON.parse(readFileSync(new URL('../public/maps/' + name + '.geojson', import.meta.url))).features)
  const chart = readFileSync(new URL('../../data/catalogs/sea-coasts.txt', import.meta.url), 'utf8')
  expect(shippingChart(coasts)).toBe(chart.replaceAll('\r\n', '\n'))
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
  // A mid-ocean diversion keeps the already passed strait. Vessel markers
  // follow the remaining course, even when the new voyage is much longer.
  const turn = { longitude: -18, latitude: 30, passed: 1, progress: 0 }
  const itinerary = { from, to, via: ['Gibraltar', 'Cape of Good Hope', 'Malacca'], turn }
  const redirected = sail(itinerary)
  const [lon, lat] = cargoPosition(redirected, .25, turn)
  expect(Math.abs(lon + 18)).toBeLessThan(.25)
  expect(Math.abs(lat - 30)).toBeLessThan(.25)
  expect(cargoPosition(redirected, .25, { ...turn, progress: .5 })[1]).toBeLessThan(0)
  expect(laneId(itinerary)).not.toBe(laneId({ ...itinerary, turn: undefined }))
  expect(laneId(itinerary)).toBe(laneId({ ...itinerary, turn: { ...turn, progress: .5 } }))
  // Leaving the Caribbean for Cape Horn must follow the Atlantic side
  // of South America even though the Panama shortcut is much shorter.
  const caribbean = { from: [-71.6, 10.63], to: [-118.216, 33.754] }
  const canal = sail({ ...caribbean, via: ['Panama'] })
  const horn = sail({ ...caribbean, via: ['Cape Horn'] })
  const atLock = ([x, y]) => Math.abs(x + 79.8) < .15 && Math.abs(y - 9.16) < .15
  expect(canal.some(atLock)).toBe(true)
  expect(horn.some(atLock)).toBe(false)
  expect(horn.some(([x, y]) => x > -45 && Math.abs(y) < 15)).toBe(true)
  expect(horn.some(([, y]) => y < -56)).toBe(true)
  expect(sail({ from: caribbean.to, to: caribbean.from, via: ['Panama'] })).toEqual([...canal].reverse())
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

test('pipelines merge only shared directions and highlight just the busy section', () => {
  const deliveries = [
    { seller: 'A', buyer: 'C', via: ['B'], valueUsd: 12, volume: 6, busySections: [1] },
    { seller: 'A', buyer: 'B', via: [], valueUsd: 4, volume: 2, busySections: [] },
    { seller: 'B', buyer: 'A', via: [], valueUsd: 2, volume: 1, busySections: [] },
  ]
  const rows = neighbors({ pipelines: { gasLine: { deliveries } } }, 'gasLine')
  const parts = pipeSections(rows, '')
  expect(parts.map(p => [p.from, p.to, p.amount, p.busy])).toEqual([
    ['A', 'B', 8, false], ['B', 'C', 6, true], ['B', 'A', 1, false],
  ])
  const chosen = laneId(rows[1])
  const separate = pipeSections(rows, chosen)
  expect(separate.find(p => p.id === chosen)?.amount).toBe(2)
  expect(separate.filter(p => p.busy)).toHaveLength(1)
})

test('overland industry flows retain their transit country and booked value', () => {
  const deliveries = [
    { seller: 'A', buyer: 'C', via: 'B', valueUsd: 12, journey: { regions: ['a1', 'b1', 'b2', 'c1'], distanceKm: 650, days: 4 } },
    { seller: 'A', buyer: 'C', via: 'D', valueUsd: 8 },
    { seller: 'B', buyer: 'C', valueUsd: 2 },
  ]
  const rows = neighbors({ direct: { deliveries } })
  expect(rows.map(l => [l.via, l.sent, l.arrived])).toEqual([[['B'], 12, 12], [['D'], 8, 8], [[], 2, 2]])
  expect(rows[0].journey.regions).toEqual(['a1', 'b1', 'b2', 'c1'])
  expect(new Set(rows.map(laneId)).size).toBe(3)
})

test('overland food links keep the two regions and show physical quantities at either border', () => {
  const local = { from: 'a', to: 'b', seller: 'AC', buyer: 'AC', units: 7, capacity: 9 }
  const exportFlow = { from: 'a', to: 'c', seller: 'AC', buyer: 'D', units: 1, capacity: 3 }
  const rows = neighbors({ foodLand: { deliveries: [local, exportFlow] } }, 'foodLand')
  expect(rows.map(l => [l.traffic, l.from, l.to, l.regional.units, l.sent])).toEqual([
    ['food', 'a', 'b', 7, 0], ['food', 'a', 'c', 1, 0],
  ])
  expect(sampleLanes(rows, 5)).toHaveLength(2)
  expect(laneId(rows[0])).not.toEqual(laneId(rows[1]))
  expect(neighbors({}, 'foodLand')).toEqual([])
})

test('map shows place names only at the selected stops and keeps the transport coordinates', () => {
  let features
  const view = { getSource: () => ({ setData: data => { features = data.features } }) }
  const names = { region: id => 'region ' + id, country: id => 'country ' + id, port: id => 'port ' + id }
  const points = { a: [12, 49], b: [14, 50], c: [17, 51] }
  const ports = new Map(Object.entries(points).map(([id, [longitude, latitude]]) =>
    [id, { id, longitude, latitude, country: id, load: .82 }]))
  const flows = [{ from: 'a', to: 'b', seller: 'a', buyer: 'b', units: 7 }, { from: 'c', to: 'b', seller: 'c', buyer: 'b', units: 6 }]
  const food = neighbors({ foodLand: { deliveries: flows } }, 'foodLand')
  const rows = flows.map(row => ({ ...row, via: [], traffic: 'oil', sent: 5, arrived: 5, afloat: 0 }))
  const lines = neighbors({ pipelines: { oilLine: { deliveries: [
    { seller: 'a', buyer: 'c', via: ['b'], busySections: [], volume: 5 },
  ] } } }, 'oilLine')
  function labels(lanes, selected) {
    const paths = new Map(lanes.map(lane => [laneId(lane), [points[lane.from], points[lane.to]]]))
    drawFreight(view, lanes, paths, ports, selected ? laneId(selected) : '', false,
      id => points[id], true, [], '', undefined, names)
    return features.filter(f => f.properties.label).map(f => [f.properties.label, f.geometry.coordinates])
  }
  expect(labels(food)).toEqual([])
  expect(labels(rows)).toEqual([])
  expect(labels(food, food[0])).toEqual([['region a', points.a], ['region b', points.b]])
  expect(features.filter(f => f.properties.label).map(f => f.properties.below)).toEqual([true, false])
  expect(labels(rows, rows[1])).toEqual([['port c', points.c], ['port b', points.b]])
  expect(labels(lines, lines[0])).toEqual([['country a', points.a], ['country b', points.b], ['country c', points.c]])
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

test('map shows major flows, local deliveries and exceptions without hiding ordinary cargo', () => {
  const lanes = Array.from({ length: 60 }, (_, i) => ({
    from: 'a', to: 'b' + i, via: [], traffic: i === 55 ? 'food' : 'oil',
    sent: 60 - i, arrived: 0, afloat: 0, slowed: i < 30, diverted: i === 58, waiting: i === 57 ? 1 : 0,
  }))
  const all = ranked([...lanes].reverse(), 'all', false)
  expect(all[0]).toBe(lanes[0])
  expect(ranked(all, 'all', true)).toHaveLength(32)
  expect(ranked(all, 'food', false)).toEqual([lanes[55]])
  const overview = sampleLanes(all, 20)
  expect(overview).toHaveLength(20)
  for (const i of [0, 30, 55, 57, 58]) expect(overview).toContain(lanes[i])
  expect(overview.filter(lane => !lane.slowed).length).toBeGreaterThanOrEqual(7)
  const local = sampleLanes(all, 20, l => l.sent <= 18)
  expect(local.filter(lane => lane.sent <= 18).length).toBeGreaterThanOrEqual(14)
  const reverse = { ...all[0], from: all[0].to, to: all[0].from }
  expect(sampleLanes([all[0], reverse], 10)).toHaveLength(1)
  expect(sampleLanes([all[0], reverse].map(l => ({ ...l, direct: true })), 10)).toHaveLength(2)
})
