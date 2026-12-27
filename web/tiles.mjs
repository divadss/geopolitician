import { readFileSync, mkdirSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { GeoJSONVT } from '@maplibre/geojson-vt'
import { detailZoom, encodeTile } from './src/atlas-tile.ts'
import { overviewGeometry } from './overview-geometry.mjs'
import { borderFiles } from './src/state-borders.ts'

// The atlas draws strokes at most 3 px wide. Keep a 16 px tile margin for
// joins and outlines, including when a world tile is scaled down at minZoom.
const borders = ['countries', 'regions']
export function buildTiles(root) {
  const load = layer => JSON.parse(readFileSync(join(root,layer+'.geojson'),'utf8'))
  const land = borders.map(load)
  // Only requested if a legal border changes during play.
  const outlines = join(root, 'tiles', 'borders')
  mkdirSync(outlines, { recursive: true })
  for (const [id, arcs] of borderFiles(land[1].features)) writeFileSync(join(outlines, id + '.json'), JSON.stringify(arcs))
  const overview = overviewGeometry(land)
  const levels = Array.from({length:4}, (_, z) => overview(z))
  const detail = {}
  for (const [i, layer] of [...borders, 'rivers'].entries()) {
    const data = land[i] ?? load(layer)
    const options = { extent:8192, buffer:2048, tolerance:layer==='rivers'?8:0, maxZoom:18, updateable:true }
    const tileOptions = layer === 'rivers' ? options : { ...options, buffer:256 }
    const full = new GeoJSONVT(data,tileOptions)
    const folder = join(root,'tiles',layer)
    mkdirSync(folder,{recursive:true})
    detail[layer === 'countries' ? 'atlas' : layer] = full
    for (let z=0;z<detailZoom;z++) {
      const reduced = levels[z]?.[i]
      const index = reduced ? new GeoJSONVT(reduced,tileOptions) : full
      for (let x=0;x<2**z;x++) for (let y=0;y<2**z;y++) {
        const bytes = encodeTile({ atlas: index }, z, x, y)
        writeFileSync(join(folder,[z,x,y].join('-')+'.pbf'),bytes)
      }
    }
    // At zoom 6+ the worker still clips the original data with its full buffer.
    const parents = new GeoJSONVT(data,{...options,tolerance:0,updateable:false,generateId:true})
    for (let x=0;x<8;x++) for (let y=0;y<8;y++) {
      const ids = new Set(parents.getTile(3,x,y)?.features.map(f=>f.id))
      const features = data.features.filter((_,i)=>ids.has(i))
      writeFileSync(join(folder,'detail-'+x+'-'+y+'.json'),JSON.stringify({type:'FeatureCollection',features}))
    }
  }
  for (const [name, tolerance] of [['neutral', 0], ['lakes', 8], ['regional-lakes', 6]]) {
    detail[name] = new GeoJSONVT(load(name), { extent:8192, buffer:2048, tolerance, maxZoom:18, updateable:true })
  }
  for (let x=0;x<2**detailZoom;x++) for (let y=0;y<2**detailZoom;y++) {
    const bytes = encodeTile(detail, detailZoom, x, y)
    writeFileSync(join(root, 'tiles', 'countries', [detailZoom, x, y].join('-')+'.pbf'), bytes)
  }
}
