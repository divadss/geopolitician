import { GeoJSONVT } from '@maplibre/geojson-vt'
import { encodeTile } from './atlas-tile'
import { mapAsset } from './map-assets'

async function index(path: string, tolerance: number) {
  const response = await fetch(mapAsset(path))
  if (!response.ok) throw Error('Map geometry unavailable')
  return new GeoJSONVT(await response.json(), {
    extent: 8192, buffer: 2048, tolerance, maxZoom: 18, updateable: true,
  })
}

// Use the same tile units, tolerances and buffer as the GeoJSON sources.
// The three small datasets are shared across all parent cells.
let common: Promise<[GeoJSONVT, GeoJSONVT, GeoJSONVT]> | undefined
async function loadCell(parent: string) {
  common ??= Promise.all([
    index('neutral.geojson', 0), index('lakes.geojson', 8), index('regional-lakes.geojson', 6),
  ]).catch(error => { common = undefined; throw error })
  const [atlas, regions, rivers, [neutral, lakes, regional]] = await Promise.all([
    index('tiles/countries' + parent, 0), index('tiles/regions' + parent, 0),
    index('tiles/rivers' + parent, 8), common,
  ])
  return { atlas, regions, rivers, neutral, lakes, 'regional-lakes': regional }
}

// Keep the four most recently used parent cells, including pending requests.
const cells = new Map<string, ReturnType<typeof loadCell>>()
function cell(parent: string) {
  const result = cells.get(parent) ?? loadCell(parent).catch(error => {
    if (cells.get(parent) === result) cells.delete(parent)
    throw error
  })
  cells.delete(parent)
  cells.set(parent, result)
  if (cells.size > 4) cells.delete(cells.keys().next().value!)
  return result
}

const pending = new Set<number>()
self.onmessage = async ({data})=>{
  if (data.cancel !== undefined) {
    pending.delete(data.cancel)
    return
  }
  const {id,z,x,y} = data
  pending.add(id)
  try {
    const parent = '/detail-'+(x >> (z-3))+'-'+(y >> (z-3))+'.json'
    const sources = await cell(parent)
    if (!pending.has(id)) return
    const bytes = encodeTile(sources, z, x, y)
    self.postMessage({id,bytes}, {transfer:[bytes.buffer]})
  } catch (e) {
    if (pending.has(id)) self.postMessage({id,error:String(e)})
  } finally { pending.delete(id) }
}
