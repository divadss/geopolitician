declare const __ATLAS_LINKS__: string
type Owners=ReadonlyMap<string,{country:{id:string}}>
let pairs:string[][]|undefined
export function adjacent(owners:Owners,transfers?:ReadonlyMap<string,string>) {
  const edges=new Map<string,Set<string>>()
  function connect(a:string,b:string) {
    if(!edges.has(a))edges.set(a,new Set())
    edges.get(a)!.add(b)
  }
  for(const [a,b] of pairs??=__ATLAS_LINKS__.split(' ').map(p=>p.split('/'))){
    const l=transfers?.get(a!)??owners.get(a!)?.country.id,r=transfers?.get(b!)??owners.get(b!)?.country.id
    if(l && r && l!==r){connect(l,r);connect(r,l)}
  }
  return edges
}
function rgb(color:string) {
  return color[0]==='#'?color.slice(1).match(/../g)!.map(c=>parseInt(c,16)):color.match(/[\d.]+/g)!.map(Number)
}
const deutan = [[.367322,.860646,-.227968],[.280085,.672501,.047413],[-.011820,.042940,.968881]]
const protan = [[.152286,1.052583,-.204868],[.114503,.786281,.099216],[-.003882,-.048116,1.051998]]
function lab(linear:number[],matrix?:number[][]){
  const [r=0,g=0,b=0]=matrix?matrix.map(row=>Math.max(0,Math.min(1,row.reduce((s,n,i)=>s+n*linear[i]!,0)))):linear
  const f=(v:number)=>v>216/24389?Math.cbrt(v):841*v/108+4/29
  const x=f((.4124*r+.3576*g+.1805*b)/.95047)
  const y=f(.2126*r+.7152*g+.0722*b)
  const z=f((.0193*r+.1192*g+.9505*b)/1.08883)
  return [116*y-16,500*(x-y),200*(y-z)]
}
const views=new Map<string,number[][]>()
function swatch(color:string){
  const saved=views.get(color)
  if(saved)return saved
  const values=rgb(color)
  const linear=values.map(n=>n/255).map(v=>v<=.04045?v/12.92:((v+.055)/1.055)**2.4)
  const result=[values,lab(linear),lab(linear,deutan),lab(linear,protan)]
  views.set(color,result)
  return result
}
// Minimum separation in regular vision and in red/green deficient vision.
// Test the actual blended fills, rather than the unblended source colors.
function separation(color:string,other:string) {
  const a=swatch(color),b=swatch(other)
  return Math.min(...[60,21,9,9].map((scale,i)=>
    Math.hypot(...a[i]!.map((n,j)=>n-b[i]![j]!))/scale))
}
export function contrastPalette(base:ReadonlyMap<string,string>,graph:Map<string,Set<string>>,changed:string[]){
  const result=new Map<string,string>()
  const pool=[...new Set(base.values())]
  for(const id of [...new Set(changed)].sort()){
    const near=Array.from(graph.get(id)??[],n=>result.get(n)??base.get(n)).filter((c):c is string=>!!c)
    const score=(c:string)=>Math.min(...near.map(n=>separation(c,n)))
    const original=base.get(id)
    if(original && score(original)>=1)continue
    let best=-1
    for(const c of pool){
      const s=score(c)
      if(s>best){best=s;result.set(id,c)}
    }
  }
  return result
}
