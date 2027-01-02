<script setup lang="ts">
import { computed } from 'vue'
import { tx } from './catalog'
import type { Approval,Cabinet,CoalitionSeat } from './model'
import SeatMap from '../visual/SeatMap.vue'

const props=defineProps<{people:Cabinet['people']; approval?:Approval|null; partners?:CoalitionSeat[]; draft?:string}>()
const chambers=computed(()=>(['seats','upper'] as const).flatMap(key=>{
 const total=props.people[key]
 if(!total)return []
 const lower=key==='seats'
 const groups=(props.people.parties??[]).map(p=>{
   const member=props.partners?.find(m=>m.party===p.id)
   const governing=props.draft?p.id===props.draft||member?.outside===false:!member?.outside&&props.people.coalition?.includes(p.id)
   return {...p,seats:p[key],governing,supportsGovernment:member?.outside}
 })
 const reform=props.approval?.body==='chamber'?(lower?props.approval.required:props.approval.upperRequired):null
 return [{key,groups,total,reform,title:!props.people.upper?tx('Parliament','Parlament'):lower?tx('Lower chamber','Dolní komora'):tx('Upper chamber','Horní komora')}]
}))
</script>
<template>
  <SeatMap v-for="c in chambers" :key="c.key" :groups="c.groups" :title="c.title" :total="c.total" :reform="c.reform" :fixed="!!draft" />
</template>
