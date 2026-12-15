declare const __TILED__: boolean
declare const __ATLAS_REVISION__: string
declare const __TERRITORY_ANCHORS__: Record<string, [number, number, number, number]>
const territoryAnchors = __TERRITORY_ANCHORS__

type MapPoint = { id: string; longitude: number; latitude: number }
export function territoryPoint<T extends MapPoint>(point: T): T {
  const anchor = territoryAnchors[point.id]
  // Never move a specific location or a ship at sea based on its region ID.
  if (!anchor || point.longitude !== anchor[0] || point.latitude !== anchor[1]) return point
  return { ...point, longitude: anchor[2], latitude: anchor[3] }
}

export function territoryMarker<T extends { territory: MapPoint }>(item: T): T {
  const territory = territoryPoint(item.territory)
  return territory === item.territory ? item : { ...item, territory }
}

export function unitIconPath(navy: boolean) {
  return navy
    ? 'M7 1h2v2h3v3L8 4.5 4 6V3h3zM.5 9 8 6.5 15.5 9l-2 4H11l-3-1.6L5 13H2.5zM1 14h4l3-1.4 3 1.4h4v1.5h-4.5L8 14.3l-2.5 1.2H1z'
    : 'M1 6 8 2l7 4v3L8 5 1 9zM1 12l7-4 7 4v3l-7-4-7 4z'
}

export function mapAsset(name: string) {
  return '/maps/' + name + '?v=' + __ATLAS_REVISION__
}

export function flagAsset(id: string, sprite: 'catalog' | 'territorial' | 'successors' = 'catalog') {
  if (['ca-qc', 'au-wa', 'ca-ab', 'us-hi'].includes(id)) sprite = 'territorial'
  if (id.startsWith('sim-') || ['cat', 'bas', 'tib', 'cor', 'fla', 'ace', 'krd', 'arvenia', 'lydia', 'vesper'].includes(id))
    sprite = 'successors'
  const file = __TILED__ && /^[\w-]+$/.test(id) ? sprite + '/' + id : sprite
  return '/flags/' + file + '.svg?v=' + __ATLAS_REVISION__ + '#flag-' + id
}
