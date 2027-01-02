import type {RankedCountry} from '../rankings'
export function samples(row:RankedCountry,key:string){
 const values=row.history.map(h=>{
 switch(key){
  case 'population':return h.population
  case 'perCapita':return h.population?h.nominalOutputUsd*12e6/h.population:null
  case 'gdp':return h.nominalOutputUsd*12
  case 'realGdp':return h.realOutputUsd*12
  case 'employment':return h.employment
  case 'support':return h.support
  case 'debt':return h.debtUsd
  default:return null
 }
 })
 return values.every((n):n is number=>typeof n==='number'&&Number.isFinite(n))?values:[]
}
export function linePath(values:number[]){
 const lo=Math.min(...values),range=Math.max(...values)-lo
 return values.map((n,i)=>(2+72*i/Math.max(1,values.length-1))+','+(range?23-20*(n-lo)/range:13)).join(' ')
}
