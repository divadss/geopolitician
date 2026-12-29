import type { FeatureCollection } from 'geojson'
import type { GeoJSONSource, Map as MapLibreMap } from 'maplibre-gl'
import type { FreightPort, FreightView } from './api'
import { borderLink, cargoPosition, chartLines, passages, type Point } from './freight-course'
import { delayed, laneId, pipeSections, volume, type DisplayLane } from './freight-lanes'
import { addChevron } from './front-symbols'

export const colors = {
  inland: '#594329', roadNight: '#edd0a3', normal: '#14576e', night: '#66d5c9',
  detour: '#78419a', detourNight: '#d8a4fa', delayed: '#b83720', delayNight: '#ff8b6a',
  selected: '#09293e', cargo: '#ffcb5c',
}
export const freightHits = ['freight-names', 'freight-passages', 'freight-cargo', 'freight-ports', 'freight-route', 'freight-hold', 'freight-land']
const before = 'country-labels'

export function installFreight(view: MapLibreMap) {
  view.addSource('freight', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } })
  for (const color of Object.values(colors)) addChevron(view, color)
  for (const id of ['freight-halo', 'freight-route', 'freight-hold', 'freight-land']) {
    const halo = id === 'freight-halo'
    const line = id === 'freight-hold' ? 'held' : id === 'freight-land' ? 'land' : 'route'
    view.addLayer({ id, type: 'line', source: 'freight',
      filter: halo ? ['any', ['==', ['get', 'active'], true], ['has', 'outline']] : ['==', ['get', 'kind'], line],
      layout: { 'line-join': 'round', 'line-cap': 'round', 'line-sort-key': ['get', 'rank'] },
      paint: {
        'line-color': halo ? ['coalesce', ['get', 'outline'], '#fff1be'] : ['get', 'color'],
        'line-width': halo ? ['+', ['get', 'weight'], ['case', ['==', ['get', 'active'], true], 3, 1.8]] : ['get', 'weight'],
        'line-opacity': halo ? ['case', ['==', ['get', 'active'], true], .95, ['*', .72, ['get', 'opacity']]] : ['get', 'opacity'],
        ...(id === 'freight-hold' ? { 'line-dasharray': [2, 2] } :
          id === 'freight-land' ? { 'line-dasharray': [3, 2] } : {}),
      },
    }, before)
  }
  view.addLayer({ id: 'freight-arrows', type: 'symbol', source: 'freight',
    filter: ['==', ['get', 'arrow'], true],
    layout: {
      'symbol-placement': 'line', 'symbol-spacing': 175, 'icon-size': .85,
      'icon-image': ['concat', 'travel-', ['get', 'color']], 'icon-rotation-alignment': 'map',
      // Several origins can share the same strait. Let chevrons collide
      // so opposite flows do not print on top of one another.
      'icon-keep-upright': false, 'icon-padding': 9,
      'symbol-sort-key': ['-', ['number', ['get', 'rank']]],
    },
  }, before)
  for (const kind of ['ports', 'cargo']) {
    view.addLayer({ id: 'freight-' + kind, source: 'freight', type: 'circle',
      filter: ['==', ['get', 'kind'], kind],
      paint: { 'circle-radius': ['get', 'radius'], 'circle-color': ['get', 'color'],
        'circle-stroke-width': kind === 'cargo' ? 1.7 : 1.1,
        'circle-stroke-color': kind === 'cargo' ? '#182e37' : '#f9f4e3',
        'circle-opacity': ['get', 'opacity'], 'circle-stroke-opacity': ['get', 'opacity'] },
    }, before)
  }
  view.addLayer({ id: 'freight-passages', source: 'freight', type: 'circle',
    filter: ['==', ['get', 'kind'], 'passage'],
    paint: {
      'circle-radius': ['get', 'radius'], 'circle-color': '#ffdf9a', 'circle-opacity': .22,
      'circle-stroke-width': 2.4, 'circle-stroke-color': ['get', 'color'],
    },
  }, before)
  // Only the focused route has place names. MapLibre resolves conflicts
  // with other labels on the map, including a country's own long name.
  view.addLayer({ id: 'freight-names', type: 'symbol', source: 'freight',
    filter: ['has', 'label'],
    layout: {
      'text-field': ['get', 'label'], 'text-font': ['Arial Bold', 'sans-serif'],
      'text-size': 13, 'text-max-width': 10, 'text-padding': 4,
      // Prefer the side away from the adjacent leg so that a short route's
      // name does not cover its only direction arrow.
      'text-variable-anchor-offset': ['case', ['==', ['get', 'below'], true],
        ['literal', ['top', [0, 1], 'left', [1, 0], 'right', [-1, 0], 'bottom', [0, -1]]],
        ['literal', ['bottom', [0, -1], 'left', [1, 0], 'right', [-1, 0], 'top', [0, 1]]]],
      'symbol-sort-key': ['coalesce', ['get', 'priority'], 0],
    },
    paint: { 'text-color': '#102934', 'text-halo-color': '#fff9e8', 'text-halo-width': 1.8 },
  })
}

export function removeFreight(view: MapLibreMap) {
  for (const layer of [...freightHits, 'freight-arrows', 'freight-halo'])
    if (view.getLayer(layer)) view.removeLayer(layer)
  if (view.getSource('freight')) view.removeSource('freight')
}

export function drawFreight(view: MapLibreMap, lanes: DisplayLane[], courses: Map<string, Point[]>,
  ports: Map<string, FreightPort>, selected: string, night: boolean,
  anchor: (country: string) => Point | undefined, local: boolean,
  restrictions: FreightView['passages'], selectedPassage: string, portFocus: FreightPort | undefined,
  names: { port: (id: string) => string; region: (id: string) => string; country: (id: string) => string; passage: (id: string) => string },
  warehouse?: { id: string; at: Point; label: string }) {
  const data: FeatureCollection = { type: 'FeatureCollection', features: [] }
  if (warehouse) data.features.push({ type: 'Feature', properties: {
    warehouse: warehouse.id, label: warehouse.label, kind: 'passage', radius: 10,
    color: night ? '#fff1be' : colors.selected,
  }, geometry: { type: 'Point', coordinates: warehouse.at } })
  // Draw a focus ring even when no sampled route reaches this terminal.
  if (portFocus) data.features.push({ type: 'Feature', properties: {
    harbor: portFocus.id, kind: 'passage', radius: 11, label: names.port(portFocus.id),
    color: portFocus.closed || portFocus.waitingUsd > 0 ? (night ? colors.delayNight : colors.delayed) : night ? colors.night : colors.normal,
  }, geometry: { type: 'Point', coordinates: [portFocus.longitude, portFocus.latitude] } })
  if (lanes[0]?.pipe) {
    const sections = pipeSections(lanes, selected)
    const max = sections[0]?.amount || 1
    const points = new Map<string, string>()
    for (const [i, section] of sections.entries()) {
      const { id, from, to, amount, busy } = section
      const a = anchor(from), b = anchor(to)
      if (!a || !b) continue
      const active = selected === id
      const opacity = active ? 1 : selected ? .18 : .95
      const color = busy ? night ? colors.delayNight : colors.delayed : night ? colors.night : colors.normal
      data.features.push({ type: 'Feature', properties: {
        id, color, kind: 'route', active, opacity, arrow: active || !selected,
        outline: night ? '#112934' : '#fff1be', rank: active ? 10000 : sections.length - i,
        weight: active ? 4 : 1 + 2.8 * Math.sqrt(amount / max),
      }, geometry: { type: 'MultiLineString', coordinates: chartLines(borderLink(a, b)) } })
      if (active) {
        points.set(from, color)
        points.set(to, color)
      }
    }
    const route = lanes.find(l => selected === laneId(l))
    const stops = route ? [route.seller, ...route.via, route.buyer] : []
    for (const [stop, color] of points) {
      const at = anchor(stop)!
      const i = stops.indexOf(stop)
      const before = i > 0 ? anchor(stops[i - 1]!) : undefined
      const after = i + 1 < stops.length ? anchor(stops[i + 1]!) : undefined
      const below = (before?.[1] ?? at[1]) + (after?.[1] ?? at[1]) > 2 * at[1]
      const endpoint = stop === route?.seller || stop === route?.buyer
      data.features.push({ type: 'Feature', properties: {
        id: selected, kind: 'ports', color, radius: endpoint ? 5.5 : 4, opacity: 1,
        label: names.country(stop), priority: endpoint ? 0 : 1, below,
      }, geometry: { type: 'Point', coordinates: at } })
    }
    view.getSource<GeoJSONSource>('freight')?.setData(data)
    return
  }
  const hubs = new Map<string, string>()
  const peak = Math.max(.001, ...lanes.map(volume))
  // Paint smaller lanes first. Use log scaling within the current filter so
  // long-distance bulk oil cannot make island deliveries invisible.
  const focused = selected ? lanes.find(l => selected === laneId(l)) : undefined
  const land = night ? colors.roadNight : colors.inland
  const delay = night ? colors.delayNight : colors.delayed
  const detour = night ? colors.detourNight : colors.detour
  const connections = new Set<string>()
  for (let i = lanes.length - 1; i >= 0; i--) {
    const lane = lanes[i]!, id = laneId(lane)
    const active = id === selected
    const path = courses.get(id)
    const emphasis = active || !selected
    if (!lane.direct) for (const port of [lane.from, lane.to]) {
      if (active || hubs.get(port) !== selected) hubs.set(port, id)
    }
    const blocked = delayed(lane)
    const color = lane.direct ? land : blocked ? delay : lane.diverted ? detour :
      active ? colors.selected : night ? colors.night : colors.normal
    if (!path?.length) continue
    const part = chartLines(path)
    if (!part.length) continue
    const weight = .85 + 2.45 * Math.log1p(30 * volume(lane) / peak) / Math.log(31)
    const opacity = active ? 1 : !emphasis ? .14 : blocked || lane.diverted ? .9 : .63
    const properties = { id, color, rank: active ? 10000 : lanes.length - i, active,
      weight: active ? 4 : weight, opacity, arrow: emphasis && (active || i < 22 || lanes.length < 45),
      kind: lane.direct ? 'land' : blocked ? 'held' : 'route' }
    data.features.push({ type: 'Feature', properties, geometry: { type: 'MultiLineString', coordinates: part } })
    if (lane.direct && active) {
      const middle = lane.journey?.regions.slice(1, -1) ?? lane.via
      const name = lane.regional ? names.region : names.country
      for (const p of [path[0], ...middle.map(anchor), path.at(-1)]) {
        if (!p) continue
        const label = p === path[0] ? name(lane.from) : p === path.at(-1) ? name(lane.to) : undefined
        const next = p === path[0] ? path[1] : path.at(-2)
        data.features.push({ type: 'Feature', properties: {
          id, kind: 'ports', color, radius: label ? 5.5 : 3.2, opacity: 1, label, below: !!next && p[1] < next[1],
        }, geometry: { type: 'Point', coordinates: p } })
      }
    }
    if (!lane.direct && (active || (local && !selected))) {
      // Link an inland party to its actual transit port. Dashed connectors
      // denote a trade relationship, not an asserted road alignment.
      for (const outbound of [true, false]) {
        const partner = outbound ? lane.seller : lane.buyer
        const port = ports.get(outbound ? lane.from : lane.to)
        if (!port || partner === port.country) continue
        const place = anchor(partner)
        const key = [partner, port.id, outbound].join('|')
        if (!place || connections.has(key)) continue
        const quay: Point = [port.longitude, port.latitude]
        const link = chartLines(outbound ? [place, quay] : [quay, place])
        if (!link.length) continue
        connections.add(key)
        data.features.push({ type: 'Feature', properties: {
          ...properties, color: land, kind: 'land', weight: active ? 2.8 : 1.8, opacity: active ? 1 : .72,
        }, geometry: { type: 'MultiLineString', coordinates: link } })
      }
    }
    if (!emphasis || !lane.afloat || (!active && i >= 20 && !lane.waiting)) continue
    const at = cargoPosition(path, lane.progress ?? 0, lane.turn)
    if (at) data.features.push({ type: 'Feature',
      properties: { id, kind: 'cargo', color: lane.waiting ? delay : colors.cargo, opacity: 1, radius: active ? 5.5 : 3.8 },
      geometry: { type: 'Point', coordinates: at } })
  }
  for (const [port, id] of hubs) {
    const p = ports.get(port)
    if (!p) continue
    const active = id === selected
    const next = active && focused ? ports.get(focused.from === port ? focused.to : focused.from) : undefined
    data.features.push({ type: 'Feature', properties: {
      id, port, kind: 'ports', below: !!next && p.latitude < next.latitude, label: active && port !== portFocus?.id ? names.port(port) : undefined,
      color: p.closed || p.waitingUsd > 0 ? delay : p.load >= .85 ? '#cf6d15' : '#123d52',
      radius: active ? 6.5 : 2.4 + 2.9 * Math.sqrt(p.load), opacity: active || !selected ? 1 : .28,
    }, geometry: { type: 'Point', coordinates: [p.longitude, p.latitude] } })
  }
  for (const p of restrictions) {
    const at = passages[p.id]
    if (!at) continue
    const focus = p.id === selectedPassage
    if (!focus && (selected || local) && !lanes.some(l =>
      (!selected || selected === laneId(l)) && l.via.includes(p.id))) continue
    data.features.push({ type: 'Feature', properties: {
      passage: p.id, kind: 'passage', label: focus ? names.passage(p.id) : undefined,
      color: p.restrictedShare > 0 ? delay : night ? '#ffd07d' : '#a05907',
      radius: focus ? 11 : p.available === 0 ? 9 : 6,
    }, geometry: { type: 'Point', coordinates: at } })
  }
  view.getSource<GeoJSONSource>('freight')?.setData(data)
}
