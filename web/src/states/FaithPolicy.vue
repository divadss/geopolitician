<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { t } from '../observer/locale'
import { denominations, type FaithCabinet } from '../faith'
import { label } from './standing'
import { tx } from './catalog'
import type { Decision } from './model'

const props=defineProps<{brief:FaithCabinet;busy:boolean}>()
const emit=defineEmits<{submit:[decision:Decision]}>()
const choices = ['freedom','minorityRights','schools','faithFunding','establish','disestablish'] as const
const key=ref<typeof choices[number]>('freedom')
const church = ref('')
const value = ref(0)
const legal = computed(()=>key.value==='establish' || key.value==='disestablish')
const current = computed(()=>{
  const law=props.brief.law
  return key.value==='schools'?law.schools:key.value==='minorityRights'?law.protection:key.value==='faithFunding'?law.funding:law.freedom
})
watch([key,current,()=>props.brief.law.established],()=>{
  value.value=current.value
  church.value=props.brief.law.established ?? ''
},{immediate:true})
const unchanged = computed(()=>key.value==='establish' ? !church.value || church.value===props.brief.law.established :
  key.value==='disestablish' ? !props.brief.law.established || props.brief.theocracy :
    value.value===current.value || !Number.isInteger(value.value) || value.value<0 || value.value>100)
function decide(){
  if(unchanged.value || props.busy)return
  emit('submit',{action:'standing',confirm:true,cabinet:{kind:'faith',key:key.value,
    amount:legal.value ? 0 : value.value,mode:key.value==='establish'?church.value:undefined}})
}
</script>
<template>
  <details class="faith-policy">
    <summary>{{ t('Religion') }} · {{ brief.law.established?t(brief.law.established):t('Secular state') }}</summary>
    <div class="policy-sheet">
      <dl>
        <div><dt>{{ t('Religious freedom') }}</dt><dd>{{ Math.round(brief.freedom!) }}/100</dd></div>
        <div><dt>{{ t('Social tension') }}</dt><dd>{{ Math.round(brief.tension) }}/100</dd></div>
        <div><dt>{{ t('Relations with religious institutions') }}</dt><dd>{{ Math.round(brief.relations!) }}/100</dd></div>
        <div><dt>{{ t('Influence in schools') }}</dt><dd>{{ Math.round(brief.schoolInfluence!) }}/100</dd></div>
        <div><dt>{{ t('Community outreach') }}</dt><dd>{{ Math.round(brief.services) }}/100</dd></div>
      </dl>
      <label>{{ tx('Policy','Opatření') }}
        <select v-model="key">
          <option v-for="k in choices" :key="k" :value="k" :disabled="k==='disestablish' && (brief.theocracy || !brief.law.established)">{{ label(k) }}</option>
        </select>
      </label>
      <label v-if="key==='establish'">{{ t('Established religion') }}
        <select v-model="church"><option disabled value="">{{ tx('Select','Vyberte') }}</option>
          <option v-for="name in denominations" :key="name" :value="name">{{ t(name) }}</option>
        </select>
      </label>
      <template v-if="!legal">
        <label>{{ tx('Current law','Platná úprava') }} {{ current }}/100 → {{ value }}/100
          <input v-model.number="value" type="range" min="0" max="100">
        </label>
        <small v-if="key==='faithFunding'">{{ tx('0–2% of public consumption for community services.','Na služby komunit lze vyčlenit 0 až 2 % veřejné spotřeby.') }}</small>
        <small v-if="key==='schools'">{{ tx('From secular instruction to religious education.','Od světské výuky po náboženské vzdělávání.') }}</small>
      </template>
      <small v-else>{{ tx('Requires constitutional consent.','Vyžaduje souhlas se změnou ústavy.') }}</small>
      <button type="button" :disabled="busy || unchanged" @click="decide">{{ tx('Submit','Předložit') }} · {{ legal?7:2 }} {{ tx('political capital','politického kapitálu') }}</button>
    </div>
  </details>
</template>
<style scoped>
.faith-policy summary { cursor:pointer; padding:.65rem 0; font-weight:600 }
.policy-sheet,.policy-sheet label { display:grid; gap:.45rem; min-width:0 }
.policy-sheet { padding:0 0 .95rem }
.policy-sheet dl>div { display:flex; gap:12px; justify-content:space-between; margin:.2rem 0 }
.policy-sheet dd { margin:0; font-variant-numeric:tabular-nums }
.policy-sheet select,.policy-sheet input { min-width:0; max-width:100%; width:100% }
</style>
