<script setup lang="ts">
import { computed,ref,watch } from 'vue'
import { groupName, type PopulationProfile } from '../communities'
import { tx } from './catalog'
import { label } from './standing'
import type { Decision } from './model'
const props=defineProps<{brief:PopulationProfile;busy:boolean}>()
const emit=defineEmits<{submit:[decision:Decision]}>()
const choices=['languageRights','languageSchools','languageOffices','single','multiple'] as const
const key=ref<typeof choices[number]>('languageRights')
const law=computed(()=>props.brief.law!)
const value=ref(0)
const current=computed(()=>key.value==='languageRights'?law.value.rights:key.value==='languageSchools'?law.value.schools:law.value.offices)
const reform=computed(()=>key.value==='single'||key.value==='multiple')
const recognized=computed(()=>{
  const names=props.brief.native.filter(x=>x.name!=='ostatní').sort((a,b)=>b.share-a.share)
  return names.filter((x,i)=>i===0 || key.value==='multiple' && x.share>=.05).slice(0,11).map(x=>x.name)
})
const blocked=computed(()=>props.busy || (reform.value
  ? !recognized.value.length || (recognized.value.join()===law.value.official.join() &&
    (key.value==='single'? law.value.offices===0:law.value.offices>=75))
  : value.value===current.value || !Number.isInteger(value.value) || value.value<0 || value.value>100))
watch([key,current],()=>value.value=current.value,{immediate:true})
function submit(){
  if(!blocked.value) emit('submit',{action:'standing',confirm:true,cabinet:{kind:'language',key:key.value,amount:reform.value?0:value.value}})
}
</script>
<template>
  <details class="language-policy">
    <summary>{{ label('language') }} · {{ law.official.map(groupName).join(', ') }}</summary>
    <div>
      <span>{{ tx('Language barrier','Jazyková bariéra') }} · {{ Math.round(brief.barrier??0) }}/100</span>
      <label>{{ tx('Policy','Opatření') }}
        <select v-model="key">
          <option v-for="k in choices" :key="k" :value="k">{{ label(k) }}</option>
        </select>
      </label>
      <template v-if="reform">
        <small>{{ tx('Constitutional amendment','Změna ústavy') }} · {{ recognized.map(groupName).join(', ') }}</small>
        <small v-if="key==='multiple'">{{ tx('Recognize up to 11 languages from 5% of residents and raise multilingual services to at least 75.','Uzná až 11 jazyků s podílem od 5 % obyvatel a zvýší vícejazyčnost úřadů nejméně na 75.') }}</small>
        <small v-else>{{ tx('Use the most common mother tongue and end multilingual office services.','Zavede nejčastější mateřštinu a ukončí vícejazyčnou obsluhu na úřadech.') }}</small>
      </template>
      <template v-else>
        <label>{{ label(key) }} · {{ current }} → {{ value }}/100
          <input v-model.number="value" type="range" min="0" max="100">
        </label>
        <small v-if="key==='languageRights'">{{ tx('Equal treatment in recruitment and public life.','Rovné zacházení při náboru a ve veřejném životě.') }}</small>
        <small v-else-if="key==='languageSchools'">{{ tx('Teaching an additional language while supporting the mother tongue.','Výuka dalšího jazyka se zachováním mateřštiny.') }}</small>
        <small v-else>{{ tx('Local offices depend on the paid administration budget.','Dostupnost služeb závisí na skutečně vyplaceném rozpočtu správy.') }}</small>
      </template>
      <button type="button" :disabled="blocked" @click="submit">{{ tx('Submit','Předložit') }} · {{ reform?7:2 }} {{ tx('political capital','politického kapitálu') }}</button>
    </div>
  </details>
</template>
<style scoped>
summary { cursor:pointer; padding:.65rem 0; font-weight:600; overflow-wrap:anywhere }
.language-policy div,label { display:grid; gap:.5rem; min-width:0 }
.language-policy div { padding-bottom:.9rem }
select,input { min-width:0; max-width:100%; width:100% }
</style>
