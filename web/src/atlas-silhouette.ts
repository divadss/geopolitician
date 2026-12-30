import type { FeatureCollection,Polygon,MultiPolygon } from 'geojson'

export const shapes=(geometry:FeatureCollection<Polygon|MultiPolygon>)=>geometry.features.map(f=>{
  const parts=f.geometry.type==='Polygon'?f.geometry.coordinates:f.geometry.coordinates.flat()
  return parts.map(ring=>{
    let lastX=-1,lastY=-1
    let path=''
    for(const [lon,lat] of ring){
      if(lon===undefined||lat===undefined) continue
      const x=Math.round((lon+180)*2),y=Math.round((90-lat)*2)
      if(x===lastX&&y===lastY) continue
      path+=(!path||Math.abs(lastX-x)>360?'M':'L')+x+','+y
      lastX=x;lastY=y
    }
    return path+'Z'
  }).join('')
}).join('')
