import type { FeatureCollection, Point } from 'geojson'
import type { LayerSpecification, Map as MapLibreMap } from 'maplibre-gl'
import { infrastructureLabels, type CivicMarker, type HistoricalTransportSite, type InfrastructureKind } from './api'
import { infrastructureIcon, siteSize } from './infrastructure-icons'
import { sitePosition } from './port-points'
import { siteRanks } from './map-scale'
import { localPlace } from './observer/place-names'
import { t } from './observer/locale'
import { eventIcon, type EventKind } from './event-icons'

export const infrastructureZoom = 5

export function addSiteIcons(view: MapLibreMap) {
  for (const kind of Object.keys(infrastructureLabels) as InfrastructureKind[]) {
    const canvas = infrastructureIcon(kind)
    const image = canvas.getContext('2d')?.getImageData(0, 0, canvas.width, canvas.height)
    if (image) view.addImage('site-' + kind, image, { pixelRatio: 2 })
  }
}

export function sitePoints(sites: HistoricalTransportSite[]): FeatureCollection<Point> {
  const ranks = siteRanks(sites)
  return { type: 'FeatureCollection', features: sites.map(sitePosition).map(site => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [site.longitude, site.latitude] },
    properties: { id: site.id, name: site.name, icon: 'site-' + site.kind, rank: ranks.get(site.id) ?? Number.MAX_SAFE_INTEGER },
  })) }
}

export function civicBadge(item: CivicMarker) {
  const [label, symbol]: [string, EventKind] = item.kind === 'Petition' ? ['Petition', 'petition'] :
    item.kind === 'Assembly' ? ['Peaceful assembly', 'assembly'] :
      item.kind === 'Strike' ? ['Strike', 'strike'] :
        item.kind === 'Verified disorder' ? ['Verified disorder', 'disorder'] : [item.kind, 'notice']
  return { symbol, name: [t(label), localPlace(item.territory.name), t(item.status)].join(' · ') }
}

export function addCivicIcons(view: MapLibreMap, items: CivicMarker[]) {
  for (const kind of new Set(items.map(item => civicBadge(item).symbol))) {
    if (view.hasImage(kind)) continue
    const canvas = eventIcon(kind)
    view.addImage(kind, canvas.getContext('2d')!.getImageData(0, 0, 72, 72), { pixelRatio: 3 })
  }
}

export function civicPoints(items: CivicMarker[]): FeatureCollection<Point> {
  return { type: 'FeatureCollection', features: items.map(item => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [item.territory.longitude, item.territory.latitude] },
    properties: { id: item.id, ...civicBadge(item) },
  })) }
}

export const pointLayers: LayerSpecification[] = [
  { id: 'infrastructure', type: 'symbol', source: 'infrastructure',
    layout: { 'icon-image': ['get', 'icon'], 'icon-size': siteSize, 'icon-padding': 1,
      'symbol-sort-key': ['get', 'rank'], visibility: 'none' } },
  { id: 'civic', type: 'symbol', source: 'civic', filter: ['!', ['has', 'point_count']],
    layout: { visibility: 'none', 'icon-image': ['get', 'symbol'], 'icon-allow-overlap': true } },
  { id: 'civic-cluster', type: 'circle', source: 'civic', filter: ['has', 'point_count'], layout: { visibility: 'none' },
    paint: {
      'circle-radius': 13, 'circle-color': '#b6dadd',
      'circle-stroke-width': 2, 'circle-stroke-color': '#22323c',
    } },
  { id: 'civic-label', type: 'symbol', source: 'civic', filter: ['has', 'point_count'],
    layout: {
      visibility: 'none', 'text-font': ['Arial Bold', 'sans-serif'], 'text-size': 12,
      'text-field': ['to-string', ['get', 'point_count_abbreviated']],
      'text-allow-overlap': true, 'text-ignore-placement': true,
    }, paint: { 'text-color': '#17272e' } },
]
