export type Bench = { id:string; name:string; seats:number; governing?:boolean; supportsGovernment?:boolean; toleratesGovernment?:boolean }
export const emptySeat = (id:string) => ['vacant','vacant-seats','unallocated-seats','undecided'].includes(id)
export function partyIndices(ids:string[]) {
  const keys = new Map<string,number>(), taken = new Set<number>()
  for(const id of [...new Set(ids)].sort()){
    if(emptySeat(id))continue
    let h=0
    for(const c of id) h=(Math.imul(h,31)+c.charCodeAt(0))>>>0
    let k=h%12
    while(taken.has(k)) k=k<11?k+1:taken.size<12?0:k+1
    keys.set(id,k)
    taken.add(k)
  }
  return keys
}

// Rows grow in proportion to arc length. Allocate rounding remainders by
// cumulative weight so even a one-seat chamber has the exact statutory total.
function layout(total:number){
  const rows=Math.max(1,Math.round(Math.sqrt(total/5.6)))
  const gap=148/rows
  // Limit each dot by both the distance between rings and the chord
  // between adjacent seats. Leave at least a fifth of the spacing clear.
  let pitch=gap
  let weight=0,used=0
  const bands=Array.from({length:rows},(_,i)=>{
    const radius=100+(i+.5)*gap
    weight+=radius
    const n=Math.round(total*weight/(174*rows))-used
    used+=n
    if(n>1)pitch=Math.min(pitch,2*radius*Math.sin(Math.PI/(2*n)))
    return {radius,n}
  })
  return {bands,r:+Math.min(11,pitch*.395).toFixed(2)}
}
export function seating(total:number){
  if(!Number.isSafeInteger(total)||total<1||total>5000)return []
  const result:{x:number;y:number;angle:number}[]=[]
  for(const {radius,n} of layout(total).bands){
    for(let j=0;j<n;j++){
      const angle=Math.PI*(j+.5)/n
      result.push({angle,x:250-radius*Math.cos(angle),y:253-radius*Math.sin(angle)})
    }
  }
  return result.sort((a,b)=>a.angle-b.angle)
}
export function seatPaths(groups:Bench[],total:number){
  const coords=seating(total)
  if(!coords.length)return []
  const {r}=layout(total)
  const dot='a'+r+','+r+' 0 1 0 '+2*r+',0a'+r+','+r+' 0 1 0 -'+2*r+',0z'
  let offset=0
  return groups.map(g=>{
    const d=coords.slice(offset,offset+g.seats).map(p=>'M'+(p.x-r).toFixed(2)+','+p.y.toFixed(2)+dot).join('')
    offset+=g.seats
    return {id:g.id,d}
  })
}
