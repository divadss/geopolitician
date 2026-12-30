import { nextTick, watch, type Ref } from 'vue'
import { prefs } from './observer/preferences'
import type {World} from './api'

// Apply only to numeric columns with a common suffix, preserving copy/paste and accessible text.
export function alignColumns(root:HTMLElement) {
  for(const table of root.querySelectorAll('table:not([aria-rowcount])')){
    const cols=new Map<number, Array<[HTMLTableCellElement,number,string]>>()
    for(const cell of table.querySelectorAll<HTMLTableCellElement>('td')){
      if(cell.childElementCount || cell.colSpan!==1)continue
      const match=/^[-+−]?[\d\s,\.]+?(?:[,.](\d{1,2}))?\s*([^\d.,]*)$/.exec(cell.textContent.trim())
      if(!match) continue
      const entries=cols.get(cell.cellIndex)??[]
      entries.push([cell,match[1]?.length??0,match[2]??''])
      cols.set(cell.cellIndex,entries)
    }
    for(const column of cols.values()){
      const max = new Set(column.map(c=>c[2])).size===1?Math.max(...column.map(c=>c[1])):0
      for(const [cell,n] of column){
        cell.toggleAttribute('data-decimal',max>n)
        if(max>n)cell.style.setProperty('--pad', (max-n+(n?0:.5))+'ch')
      }
    }
  }
}

export function observeClose(world: Ref<World|undefined>,selected: Ref<string>){
  watch(()=>world.value?.settledMonth,async (next,last)=>{
    if(!last||!next||next<=last||world.value?.historical||prefs.reduced||prefs.saver)return
    const id=selected.value
    const rows=[...document.querySelectorAll<HTMLElement>('.territory-body dd, .ledger-strip button span:last-child, dialog[open] dd')]
    const text=rows.map(node=>node.textContent)
    await nextTick()
    if(id!==selected.value)return
    rows.forEach((node,i)=>{
      if(node.isConnected && node.textContent!==text[i]){
        node.classList.add('updated-number')
        setTimeout(()=>node.classList.remove('updated-number'),1700)
      }
    })
  },{flush:'sync'})
}
