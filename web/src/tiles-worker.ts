import { GeoJSONVT } from '@maplibre/geojson-vt'
import { fromGeojsonVt } from '@maplibre/vt-pbf'

const indexes = new Map<string,Promise<GeoJSONVT>>()
function index(url:string, layer:string) {
  let result = indexes.get(url)
  if (!result) {
    result = fetch(url).then(async response=>{
      if (!response.ok) throw Error('Map geometry unavailable')
      return new GeoJSONVT(await response.json(),{
        extent:8192, buffer:2048, tolerance:layer==='rivers'?8:0, maxZoom:18, updateable:true,
      })
    }).catch(error=>{indexes.delete(url);throw error})
    if (indexes.size >= 12) indexes.delete(indexes.keys().next().value!)
  }
  indexes.delete(url)
  indexes.set(url,result)
  return result
}
self.onmessage = async ({data:{id,url,layer,z,x,y}})=>{
  try {
    const tile = (await index(url,layer)).getTile(z,x,y)
    const bytes = tile?.features.length ? fromGeojsonVt({atlas:tile},{version:2,extent:8192}) : new Uint8Array()
    self.postMessage({id,bytes}, {transfer:[bytes.buffer]})
  } catch (e) {
    self.postMessage({id,error:String(e)})
  }
}
