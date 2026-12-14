import type { FeatureCollection, Point } from 'geojson'
import type { LayerSpecification, Map as MapLibreMap } from 'maplibre-gl'
import { infrastructureLabels, type CivicMarker, type HistoricalTransportSite, type InfrastructureKind } from './api'
import { infrastructureIcon } from './infrastructure-icons'
import { localPlace } from './observer/place-names'
import { t } from './observer/locale'

export const infrastructureZoom = 5

export function addSiteIcons(view: MapLibreMap) {
  for (const kind of Object.keys(infrastructureLabels) as InfrastructureKind[]) {
    const canvas = infrastructureIcon(kind, true)
    const image = canvas.getContext('2d')?.getImageData(0, 0, canvas.width, canvas.height)
    if (image) view.addImage('site-' + kind, image, { pixelRatio: 2 })
  }
}

export function sitePoints(sites: HistoricalTransportSite[]): FeatureCollection<Point> {
  return { type: 'FeatureCollection', features: sites.map(site => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [site.longitude, site.latitude] },
    properties: { id: site.id, name: site.name, icon: 'site-' + site.kind },
  })) }
}

export function civicBadge(item: CivicMarker) {
  const [label, symbol, color] = item.kind === 'Petition' ? ['Petition', 'P', '#b6dadd'] :
    item.kind === 'Assembly' ? ['Peaceful assembly', 'A', '#a8d59e'] :
      item.kind === 'Strike' ? ['Strike', 'S', '#f4d18c'] :
        item.kind === 'Verified disorder' ? ['Verified disorder', 'D', '#f09c89'] : [item.kind, 'N', '#c4b8ef']
  return { symbol, color, name: [t(label), localPlace(item.territory.name), t(item.status)].join(' · ') }
}

export function civicPoints(items: CivicMarker[]): FeatureCollection<Point> {
  return { type: 'FeatureCollection', features: items.map(item => ({
    type: 'Feature',
    geometry: { type: 'Point', coordinates: [item.territory.longitude, item.territory.latitude] },
    properties: { id: item.id, ...civicBadge(item) },
  })) }
}

export const pointLayers: LayerSpecification[] = [
  { id: 'infrastructure', type: 'symbol', source: 'infrastructure', minzoom: infrastructureZoom,
    layout: { 'icon-image': ['get', 'icon'], 'icon-padding': 1, visibility: 'none' } },
  { id: 'civic', type: 'circle', source: 'civic', layout: { visibility: 'none' },
    paint: {
      'circle-radius': ['case', ['has', 'point_count'], 13, 10],
      'circle-color': ['coalesce', ['get', 'color'], '#b6dadd'],
      'circle-stroke-width': 2, 'circle-stroke-color': '#22323c',
    } },
  { id: 'civic-label', type: 'symbol', source: 'civic',
    layout: {
      visibility: 'none', 'text-font': ['Arial Bold', 'sans-serif'], 'text-size': 12,
      'text-field': ['to-string', ['coalesce', ['get', 'point_count_abbreviated'], ['get', 'symbol']]],
      'text-allow-overlap': true, 'text-ignore-placement': true,
    }, paint: { 'text-color': '#17272e' } },
]
