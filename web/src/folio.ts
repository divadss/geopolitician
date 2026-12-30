import { ref, watch } from 'vue'
import { language } from './format'

export function copy(en:string,cs:string){return language.value==='cs'?cs:en}
export function localList<T>(key:string) {
  function read():T[]{
    try{
      const data=JSON.parse(localStorage.getItem('geo.folio.'+key)??'[]')
      if(Array.isArray(data))return data
    }catch{ /* local persistence may be disabled */ }
    return []
  }
  const items=ref(read())
  watch(items,value=>{
    try{localStorage.setItem('geo.folio.'+key,JSON.stringify(value))}catch{ /* session only */ }
  },{deep:true})
  return items
}
