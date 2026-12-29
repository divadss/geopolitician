import type { FeatureCollection } from 'geojson'
import type { GeoJSONSource, Map as MapLibreMap } from 'maplibre-gl'
import type { FreightPort, FreightView } from './api'
import { cargoPosition, chartLines, passages, type Point } from './freight-course'
import { delayed, laneId, stressed, volume, type DisplayLane } from './freight-lanes'
import { addChevron } from './front-symbols'

export const colors = {
  inland: '#594329', roadNight: '#edd0a3', normal: '#14576e', night: '#66d5c9',
  detour: '#78419a', detourNight: '#d8a4fa', delayed: '#b83720', delayNight: '#ff8b6a',
  selected: '#09293e', cargo: '#ffcb5c',
}
export const freightHits = ['freight-passages', 'freight-cargo', 'freight-ports', 'freight-route', 'freight-hold', 'freight-land']
const before = 'country-labels'

export function installFreight(view: MapLibreMap) {
  view.addSource('freight', { type: 'geojson', data: { type: 'FeatureCollection', features: [] } })
  for (const color of Object.values(colors)) addChevron(view, color)
  for (const id of ['freight-halo', 'freight-route', 'freight-hold', 'freight-land']) {
    const halo = id === 'freight-halo'
    const line = id === 'freight-hold' ? 'held' : id === 'freight-land' ? 'land' : 'route'
    view.addLayer({ id, type: 'line', source: 'freight',
      filter: halo ? ['==', ['get', 'active'], true] : ['==', ['get', 'kind'], line],
      layout: { 'line-join': 'round', 'line-cap': 'round', 'line-sort-key': ['get', 'rank'] },
      paint: {
        'line-color': halo ? '#fff1be' : ['get', 'color'],
        'line-width': halo ? ['+', ['get', 'weight'], 3] : ['get', 'weight'],
        'line-opacity': halo ? .95 : ['get', 'opacity'],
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
}

export function removeFreight(view: MapLibreMap) {
  for (const layer of [...freightHits, 'freight-arrows', 'freight-halo'])
    if (view.getLayer(layer)) view.removeLayer(layer)
  if (view.getSource('freight')) view.removeSource('freight')
}

export function drawFreight(view: MapLibreMap, lanes: DisplayLane[], courses: Map<string, Point[]>,
  ports: Map<string, FreightPort>, selected: string, night: boolean,
  anchor: (country: string) => Point | undefined, local: boolean,
  restrictions: FreightView['passages'], selectedPassage: string) {
  const data: FeatureCollection = { type: 'FeatureCollection', features: [] }
  const hubs = new Map<string, string>()
  const peak = Math.max(.001, ...lanes.map(volume))
  // Paint smaller lanes first. Use log scaling within the current filter so
  // long-distance bulk oil cannot make island deliveries invisible.
  const activePort = new Set<string>()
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
      if (active) activePort.add(port)
      if (!activePort.has(port) || active) hubs.set(port, id)
    }
    const blocked = delayed(lane)
    const color = lane.direct && !lane.pipe ? land : blocked || stressed(lane) ? delay : lane.diverted ? detour :
      active ? colors.selected : night ? colors.night : colors.normal
    if (!path?.length) continue
    const part = chartLines(path)
    if (!part.length) continue
    const weight = .85 + 2.45 * Math.log1p(30 * volume(lane) / peak) / Math.log(31)
    const opacity = active ? 1 : !emphasis ? .14 : blocked || lane.diverted ? .9 : .63
    const properties = { id, color, rank: active ? 10000 : lanes.length - i, active,
      weight: active ? 4 : weight, opacity, arrow: emphasis && (active || i < 22 || lanes.length < 45),
      kind: lane.direct && !lane.pipe ? 'land' : blocked ? 'held' : 'route' }
    data.features.push({ type: 'Feature', properties, geometry: { type: 'MultiLineString', coordinates: part } })
    if (lane.direct && active) {
      for (const stop of [lane.seller, ...lane.via, lane.buyer]) {
        const p = anchor(stop)
        if (!p) continue
        data.features.push({ type: 'Feature', properties: {
          id, kind: 'ports', color, radius: stop === lane.seller || stop === lane.buyer ? 5.5 : 4, opacity: 1,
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
    const at = cargoPosition(path, lane.progress ?? 0)
    if (at) data.features.push({ type: 'Feature',
      properties: { id, kind: 'cargo', color: lane.waiting ? delay : colors.cargo, opacity: 1, radius: active ? 5.5 : 3.8 },
      geometry: { type: 'Point', coordinates: at } })
  }
  for (const [port, id] of hubs) {
    const p = ports.get(port)
    if (!p) continue
    const active = activePort.has(port)
    data.features.push({ type: 'Feature', properties: {
      id, port, kind: 'ports', color: p.waitingUsd > 0 ? delay : p.load >= .85 ? '#cf6d15' : '#123d52',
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
      passage: p.id, kind: 'passage', color: p.restrictedShare > 0 ? delay : night ? '#ffd07d' : '#a05907',
      radius: focus ? 11 : p.available === 0 ? 9 : 6,
    }, geometry: { type: 'Point', coordinates: at } })
  }
  view.getSource<GeoJSONSource>('freight')?.setData(data)
}
