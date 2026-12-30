import {shallowRef} from 'vue'
export const isolatedWar=shallowRef<{id:string;branch:string;title:string;fronts:Set<string>}>()
import {localList} from './folio'
import type {WorldEvent} from './api'
export type FollowedWar={id:string;branch:string;title:string;regions:string[];countries:string[];start?:string;end?:string}
export const followedWars=localList<FollowedWar>('wars')
export function relevant(war:FollowedWar,e:WorldEvent){
  if(war.start && e.date<war.start||war.end && e.date>war.end)return false
  if(e.causeId===war.id||e.id===war.id)return true
  return /war|military|front|army|battle|occupation|peace|strike|bombard|naval|siege|invasion|air_raid|armistice|ceasefire|missile/.test(e.type)
    && war.countries.includes(e.countryId)
    && (!!e.regionId&&war.regions.includes(e.regionId)||!!e.partnerCountryId&&war.countries.includes(e.partnerCountryId))
}
