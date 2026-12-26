import { addProtocol, setWorkerUrl, type LayerSpecification, type VectorSourceSpecification } from 'maplibre-gl'
import mapWorkerUrl from 'maplibre-gl/dist/maplibre-gl-worker.mjs?worker&url'
import { mapAsset } from './map-assets'
import { detailZoom } from './atlas-tile'

declare const __TILED__: boolean
declare const __COUNTRY_COLORS__: Record<string,string>
export const tiled = __TILED__
export const countryColors = __COUNTRY_COLORS__
let next = 0
let worker: Worker | undefined
const pending = new Map<number,(value:{bytes:Uint8Array;error?:string})=>void>()

// Vite fingerprints both bundles, so MapLibre cannot locate its worker relative to its own URL.
setWorkerUrl(mapWorkerUrl)
addProtocol('atlas',async (request, controller) => {
  const {hostname:layer,pathname} = new URL(request.url)
  const [z=0,x=0,y=0] = pathname.slice(1).split('/').map(Number)
  const root = 'tiles/'+layer+'/'
  const signal = controller.signal
  if (z <= detailZoom) {
    const result = await fetch(mapAsset(root+[z,x,y].join('-')+'.pbf'),{signal})
    if (!result.ok) throw Error('Map tile unavailable')
    return {data:await result.arrayBuffer()}
  }
  if (!worker) {
    worker = new Worker(new URL('./tiles-worker.ts',import.meta.url),{type:'module'})
    worker.onmessage = ({data})=>pending.get(data.id)?.(data)
    worker.onerror = event=>{
      for (const finish of pending.values()) finish({error:event.message,bytes:new Uint8Array()})
      worker?.terminate()
      worker = undefined
    }
  }
  const id = ++next
  return new Promise<{data:ArrayBuffer}>((resolve,reject)=>{
    const cancel = ()=>{
      if (pending.delete(id)) worker?.postMessage({cancel:id})
      reject(new DOMException('Aborted','AbortError'))
    }
    if (signal.aborted) return cancel()
    signal.addEventListener('abort',cancel,{once:true})
    pending.set(id,({bytes,error})=>{
      signal.removeEventListener('abort',cancel)
      pending.delete(id)
      if (error) reject(Error(error))
      else resolve({data:bytes.buffer as ArrayBuffer})
    })
    worker!.postMessage({id,z,x,y})
  })
})

export function vector(layer:string): VectorSourceSpecification {
  return {type:'vector',tiles:['atlas://'+layer+'/{z}/{x}/{y}'],maxzoom:layer === 'countries' ? 13 : detailZoom - 1}
}

// In the regional view, MapLibre can reuse the same tile clipping mask
// across fills, borders and water without changing their stacking order.
const detailSources = new Set(['regions', 'neutral', 'lakes', 'regional-lakes', 'rivers'])
export function detailLayers(layers: LayerSpecification[], ids: Map<string, string>) {
  const result: LayerSpecification[] = []
  // Keep each run of detail layers together. Even a hidden layer can
  // trigger a mask switch if its source is visible at the current zoom.
  const group: LayerSpecification[] = []
  for (const layer of layers) {
    if ((layer.type !== 'fill' && layer.type !== 'line') || !detailSources.has(layer.source)) {
      result.push(...group, layer)
      group.length = 0
      continue
    }
    const detail = { ...layer, source: 'countries', 'source-layer': layer.source }
    if ((layer.minzoom ?? 0) >= detailZoom) {
      group.push(detail)
    } else {
      const id = layer.id + '-detail'
      ids.set(layer.id, id)
      result.push({ ...layer, maxzoom: detailZoom })
      group.push({ ...detail, id, minzoom: detailZoom })
    }
  }
  result.push(...group)
  return result
}
