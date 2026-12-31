import { numberFormat } from './format'
import type { Theme } from './observer/atlas'

export const denominations = ['Christianity','Catholic','Protestant','Orthodox','Anglican','Other Christian',
  'Islam','Sunni','Shia','Ibadi','Alawite','Ahmadi','Nation of Islam','Other Muslim',
  'Shinto','Taoism','Jainism','Bahai','Zoroastrianism','Confucianism','Syncretic','Indigenous traditions',
  'Other traditions','Hinduism','Buddhism','Judaism','Sikhism']
export type FaithLaw = { established: string|null; freedom:number; protection:number; schools:number; funding:number;
  reformed:string|null; reaction:number }
export type FaithBrief = { practice:number; tension:number; exclusion:number; services:number; site?:string|null;
  law?:FaithLaw; freedom?:number; tolerance?:number; schoolInfluence?:number; polarization?:number; relations?:number;
  refugees?:number; protest?:string|null; history?:{date:string; practice:number; shares:Record<string,number>}[] }
export type FaithCabinet = FaithBrief & { law:FaithLaw; grants:number; theocracy:boolean }
type Values = Record<string,[number,number]>
export type FaithLayer = { names:string[]; national:Values; local:Values }
const groups = ['Catholic','Protestant','Orthodox','Sunni','Shia','Hinduism','Buddhism','Judaism','Unaffiliated','Other traditions']
const colors = ['#396abb','#77bed7','#8761ac','#39976d','#a5c453','#e4823a','#f0c84b','#bf5472','#8a959f','#ab8765']
export function faithTheme(layer:FaithLayer|undefined, group:string, t:(s:string)=>string): Theme {
  const values = new Map<string,number>()
  const display = new Map<string,string>()
  const regional = { values:new Map<string,number>(), display:new Map<string,string>() }
  const format = numberFormat({style:'percent',maximumFractionDigits:1})
  function fill(rows:Values, target:typeof regional) {
    for(const [id,[index,rate]] of Object.entries(rows)){
      const name = group || layer!.names[index]!
      const bucket = groups.indexOf(name === 'Anglican' ? 'Protestant' : name)
      target.values.set(id, group ? rate/100 : bucket < 0 ? groups.length-1 : bucket)
      target.display.set(id, t(name) + ' · ' + format.format(rate/10000))
    }
  }
  if(layer){
    fill(layer.national,{values,display})
    fill(layer.national,regional)
    fill(layer.local,regional)
  }
  return group ? {values,display,regional,label:t(group),legend:['< 1 %','1–10 %','10–25 %','25–50 %','50–75 %','≥ 75 %'],
    bounds:[1,10,25,50,75],colors:['#ebe9dc','#badbcc','#78bdb8','#458fa5','#345a8b','#422c61']}
    : {values,display,regional,label:t('Largest affiliation'),legend:groups,bounds:groups.slice(1).map((_,i)=>i+1),colors}
}
