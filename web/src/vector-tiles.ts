import { addProtocol, type VectorSourceSpecification } from 'maplibre-gl'
import { mapAsset } from './map-assets'

declare const __TILED__: boolean
declare const __COUNTRY_COLORS__: Record<string,string>
export const tiled = __TILED__
export const countryColors = __COUNTRY_COLORS__
let next = 0
let worker: Worker | undefined
const pending = new Map<number,(value:{bytes:Uint8Array;error?:string})=>void>()

addProtocol('atlas',async (request, controller) => {
  const {hostname:layer,pathname} = new URL(request.url)
  const [z=0,x=0,y=0] = pathname.slice(1).split('/').map(Number)
  const root = 'tiles/'+layer+'/'
  const signal = controller.signal
  if (z <= 5) {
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
  const url = mapAsset(root+'detail-'+(x >> (z-3))+'-'+(y >> (z-3))+'.json')
  return new Promise<{data:ArrayBuffer}>((resolve,reject)=>{
    const cancel = ()=>{pending.delete(id);reject(new DOMException('Aborted','AbortError'))}
    if (signal.aborted) return cancel()
    signal.addEventListener('abort',cancel,{once:true})
    pending.set(id,({bytes,error})=>{
      signal.removeEventListener('abort',cancel)
      pending.delete(id)
      if (error) reject(Error(error))
      else resolve({data:bytes.buffer as ArrayBuffer})
    })
    worker!.postMessage({id,url,layer,z,x,y})
  })
})

export function vector(layer:string): VectorSourceSpecification {
  return {type:'vector',tiles:['atlas://'+layer+'/{z}/{x}/{y}'],maxzoom:13}
}
