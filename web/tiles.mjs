import { readFileSync, mkdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { GeoJSONVT } from '@maplibre/geojson-vt'
import { fromGeojsonVt } from '@maplibre/vt-pbf'

// Match MapLibre's GeoJSON renderer, including the 128 px edge buffer.
// Large-scale tiles are clipped from the original coordinates in a worker;
// never stretch a low-zoom tile across a detailed map.
export function buildTiles(root) {
  for (const layer of ['countries','regions','rivers']) {
    const data = JSON.parse(readFileSync(join(root,layer+'.geojson'),'utf8'))
    const options = { extent:8192, buffer:2048, tolerance:layer==='rivers'?8:0, maxZoom:18, updateable:true }
    const index = new GeoJSONVT(data,options)
    const folder = join(root,'tiles',layer)
    mkdirSync(folder,{recursive:true})
    for (let z=0;z<=5;z++) {
      for (let x=0;x<2**z;x++) for (let y=0;y<2**z;y++) {
        const tile = index.getTile(z,x,y)
        const bytes = tile?.features.length ? fromGeojsonVt({atlas:tile},{version:2,extent:8192}) : new Uint8Array()
        writeFileSync(join(folder,[z,x,y].join('-')+'.pbf'),bytes)
      }
    }
    // A buffered parent contains every child, including features on the date line.
    const parents = new GeoJSONVT(data,{...options,tolerance:0,updateable:false,generateId:true})
    for (let x=0;x<8;x++) for (let y=0;y<8;y++) {
      const ids = new Set(parents.getTile(3,x,y)?.features.map(f=>f.id))
      const features = data.features.filter((_,i)=>ids.has(i))
      writeFileSync(join(folder,'detail-'+x+'-'+y+'.json'),JSON.stringify({type:'FeatureCollection',features}))
    }
  }
}
