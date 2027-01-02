<script lang="ts">
// Render the shared silhouette once. Drawing every coast in every story made
// scrolling a full edition especially expensive on software-rendered maps.
declare const __LAND_SHAPES__:string
function baseMap() {
  const c = document.createElement('canvas')
  c.width = 1440
  c.height = 720
  const ctx = c.getContext('2d')
  if (!ctx) return ''
  ctx.scale(2, 2)
  ctx.fillStyle = '#b9c9b5'
  ctx.strokeStyle = '#71908a'
  ctx.lineWidth = .28
  const land = new Path2D(__LAND_SHAPES__)
  ctx.fill(land)
  ctx.stroke(land)
  return c.toDataURL()
}
let background: string | undefined
</script>
<script setup lang="ts">
import {computed,inject,useId} from 'vue'
import {atlasContext} from './atlas-context'
import {localRegion} from './observer/place-names'
import {displayCountry} from './observer/preferences'
const props=defineProps<{ids:string[];label:string;routes?:string[][];colors?:Record<string,string>;wide?:boolean;directed?:boolean;moving?:boolean;interactive?:boolean;stations?:boolean}>()
const geo=inject(atlasContext)
const marker=useId()
const emit=defineEmits<{choose:[id:string]}>()
const land = background ??= baseMap()
const extent=computed(()=>{
  const points=Array.from(new Set([...props.ids,...(props.routes?.flat()??[])])).flatMap(id=>{
    const ref=geo?.points.value.get(id)
    if(!ref)return []
    const p=ref.region??ref.country
    return [{id,name:ref.region?localRegion(ref.region):displayCountry(ref.country),
      x:(180+p.longitude)*2,y:(90-p.latitude)*2}]
  })
  const x=points.map(p=>p.x),y=points.map(p=>p.y)
  const low=Math.min(...x),high=Math.max(...x)
  if(high-low>360 && points.every(p=>Math.abs(p.x-360)>110))for(const p of points)if(p.x<360)p.x+=720
  const west=Math.min(...points.map(p=>p.x)),east=Math.max(...points.map(p=>p.x))
  const south=Math.max(...y),north=Math.min(...y)
  const width=Math.min(720,Math.max(108,(south-north)*2+48,east-west+54))
  const left=(west+east-width)/2
  const top=Math.max(0,Math.min(360-width/2,(north+south-width/2)/2))
  const byId=new Map(points.map(p=>[p.id,p]))
  const lines=props.routes?.flatMap(path=>path.slice(1).flatMap((id,i)=>{
    const a=byId.get(path[i]!),b=byId.get(id)
    return a&&b&&Math.abs(a.x-b.x)<=360?['M'+a.x+' '+a.y+'L'+b.x+' '+b.y]:[]
  }))
  return {points,lines,width,left,view:[left,top,width,width/2].join(' ')}
})
</script>
<template>
  <svg v-if="extent.points.length" class="inset-atlas" :class="{wide}" :viewBox="extent.view" role="img" :aria-label="label">
    <image :href="land" width="720" height="360" />
    <image v-if="extent.left<0||extent.left+extent.width>720" :href="land" width="720" height="360" :x="extent.left<0?-720:720" />
    <defs v-if="directed">
      <marker :id="marker" markerUnits="userSpaceOnUse" :markerWidth="extent.width*.035" :markerHeight="extent.width*.035" viewBox="0 0 10 10" refX="8" refY="5" orient="auto">
        <path d="M1 1L9 5 1 9z" fill="#613214" />
      </marker>
    </defs>
    <path v-for="(line,index) in extent.lines" :key="index" :d="line" :class="{moving}" :marker-end="directed?'url(#'+marker+')':undefined" stroke="#764221" fill="none" stroke-width="1.5" vector-effect="non-scaling-stroke" stroke-dasharray="4 2" />
    <g v-for="p in extent.points" :key="p.id" :style="{cursor:interactive?'pointer':undefined}" @click="interactive&&emit('choose',p.id)">
      <path v-if="stations" :transform="'translate('+p.x+' '+p.y+') scale('+extent.width*.0015+')'" d="M-8 -8H8V8H-8zM-8-8L8 8M-8 8L8-8" :fill="colors?.[p.id]??'#16406d'" stroke="white" stroke-width="1.8"><title>{{ p.name }}</title></path>
      <circle
        v-else :cx="p.x" :cy="p.y" :r="extent.width*(wide?.009:.029)"
        :fill="colors?.[p.id]??'#a74225'" stroke="white" stroke-width="1.2" vector-effect="non-scaling-stroke"
      >
        <title>{{ p.name }}</title>
      </circle>
    </g>
  </svg>
</template>
<style scoped>
@keyframes supply-flow{to{stroke-dashoffset:-24}}
@media(prefers-reduced-motion:no-preference){:root:not(.still) path.moving{animation:supply-flow 2.4s linear infinite}}
svg.inset-atlas{overflow:hidden;background:#668f9e;display:block;width:118px;height:auto;float:right;margin:4px 0 8px 12px}
svg.inset-atlas.wide{width:100%;margin:12px auto;float:none}
</style>
