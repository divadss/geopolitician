import { language as displayLanguage, numberFormat } from './format'
import type { Theme } from './observer/atlas'
import type { FaithLayer } from './faith'
import english from './observer/community-en.json' with { type: 'json' }

export type GroupShare = { name:string; share:number }
export type LanguageLaw = { official:string[]; rights:number; schools:number; offices:number; reformed?:string }
export type PopulationProfile = {
  nationalities:GroupShare[]; native:GroupShare[]; learned:GroupShare[]; law?:LanguageLaw
  integration?:number; autonomy?:number; barrier?:number; exclusion?:number; grievance?:number; diasporaVoice?:number
  hiringPenalty?:number
}
export function groupName(name:string) {
  return displayLanguage.value === 'cs' ? name : (english as Record<string,string>)[name] ?? name
}

export function communityTheme(layer:FaithLayer|undefined, group:string, language:boolean, t:(s:string)=>string): Theme {
  const values = new Map<string,number>()
  const display = new Map<string,string>()
  const regional = { values:new Map<string,number>(), display:new Map<string,string>() }
  const format = numberFormat({style:'percent',maximumFractionDigits:2})
  function fill(rows:FaithLayer['local'], target:typeof regional) {
    for(const [id,[index,rate]] of Object.entries(rows)){
      const name = group || layer?.names[index]
      if (!name) continue
      target.values.set(id,rate/100)
      target.display.set(id,groupName(name) + ' · ' + format.format(rate/10000))
    }
  }
  if(layer){
    fill(layer.national,{values,display})
    fill(layer.national,regional)
    fill(layer.local,regional)
  }
  const label = group ? groupName(group) : t(language ? 'Leading mother tongue' : 'Largest nationality')
  const bounds = group ? [1,5,20,50,75] : [25,50,65,80,95]
  return {values,display,regional,label,bounds,
    legend:bounds.map((x,i)=> (i===0?'< ':bounds[i-1]+'–')+x+' %').concat('≥ '+bounds.at(-1)+' %'),
    colors: language ? ['#ebe9dc','#badbcc','#78bdb8','#458fa5','#345a8b','#422c61']
      : ['#f4eddd','#e9d491','#dba665','#bf7048','#964448','#532e49']}
}
