// The list, the selected country and the map use the same display precision.
// Null is missing data. A measured zero still belongs on an impact map.
export function valueRanks<T extends {id:string}>(
  data:readonly T[], read:(row:T)=>number|null|undefined, format:(value:number)=>string, zeroUnranked:boolean,
) {
  const rows=data.flatMap(row=>{
    const value=read(row)
    return value==null?[]:[{id:row.id,value,label:format(value)}]
  }).sort((a,b)=>b.value-a.value||a.id.localeCompare(b.id))
  let rank=0
  return rows.map(({id,value,label},i)=>{
    if(label!==rows[i-1]?.label)rank=i+1
    return {id,label,rank:zeroUnranked&&value===0?null:rank}
  })
}
