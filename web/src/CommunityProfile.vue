<script setup lang="ts">
import Signals from './visual/MetricPlot.vue'

import { computed, ref, watch } from 'vue'
import { groupName, type PopulationProfile } from './communities'
import { numberFormat } from './format'
import { tx } from './states/catalog'
const props = defineProps<{report:PopulationProfile}>()
const tabs = computed(()=>({
  nationalities:tx('Nationality','Národnost'), native:tx('Mother tongue','Mateřština'), learned:tx('Additional languages','Další jazyky')
}))
const tab = ref<keyof typeof tabs.value>('nationalities')
const more = ref(false)
watch(tab,()=>more.value=false)
const rows = computed(()=>props.report[tab.value].filter(x=>x.share>=.00005).sort((a,b)=>b.share-a.share))
const percent = numberFormat({style:'percent',maximumFractionDigits:2})
const scores = computed(()=>[
  [tx('Integration','Integrace'),props.report.integration],
  [tx('Local autonomy','Místní autonomie'),props.report.autonomy],
  [tx('Language barrier','Jazyková bariéra'),props.report.barrier],
  [tx('Unequal access to work','Nerovný přístup k práci'),props.report.exclusion],
  [tx('Local grievances','Místní nespokojenost'),props.report.grievance],
  [tx('Diaspora influence','Vliv diaspory'),props.report.diasporaVoice],
].filter((x):x is [string,number]=>typeof x[1]==='number'))
</script>
<template>
  <section class="community-profile">
    <h3>{{ tx('Nationalities and languages','Národnosti a jazyky') }}</h3>
    <p v-if="report.law">{{ tx('Official languages','Úřední jazyky') }} · {{ report.law.official.map(groupName).join(', ') }}</p>
    <div class="dimensions" role="group" :aria-label="tx('Composition','Složení obyvatel')">
      <button v-for="(label,id) in tabs" :key="id" type="button" :aria-pressed="tab===id" @click="tab=id">{{ label }}</button>
    </div>
    <p v-if="tab==='learned'">{{ tx('Share of all residents who learned each language. One person may know several.','Podíl všech obyvatel, kteří se jazyk naučili jako další. Jeden člověk může ovládat více jazyků.') }}</p>
    <p v-if="tab==='nationalities'">{{ tx('Self-identification can differ from citizenship.','Národnost se může lišit od občanství.') }}</p>
    <Signals
      v-if="rows.length" :title="tabs[tab]" :kind="tab==='learned'?'bar':'ring'" :format="percent.format"
      :rows="rows.map(r=>({name:groupName(r.name),value:r.share}))"
    />
    <div v-for="row in more ? rows : rows.slice(0,5)" :key="row.name" class="group-share">
      <span>{{ groupName(row.name) }}</span><strong>{{ percent.format(row.share) }}</strong>
      <i><b :style="{width:100*row.share+'%'}" /></i>
    </div>
    <p v-if="!rows.length">{{ tx('No recorded shares','Bez zaznamenaných podílů') }}</p>
    <button v-if="rows.length>5" type="button" :aria-expanded="more" @click="more=!more">{{ more?tx('Show less','Sbalit'):tx('Show all','Zobrazit vše')+' ('+rows.length+')' }}</button>
    <details v-if="scores.length">
      <summary>{{ tx('Integration and access','Integrace a dostupnost služeb') }}</summary>
      <dl>
        <div v-for="[name,value] in scores" :key="name"><dt>{{ name }}</dt><dd>{{ Math.round(value) }}/100</dd></div>
        <div v-if="report.hiringPenalty!=null"><dt>{{ tx('Hiring penalty','Omezení náboru') }}</dt><dd>{{ percent.format(report.hiringPenalty) }}</dd></div>
      </dl>
    </details>
  </section>
</template>
<style scoped>
.community-profile { margin-block:1.2rem; overflow-wrap:anywhere; min-width:0 }
.dimensions { display:flex; flex-wrap:wrap; gap:.3rem; margin:.6rem 0 }
.dimensions button { font-size:.86em; min-height:2.1rem; padding:.35rem .5rem; flex:1 0 auto }
.dimensions button[aria-pressed=true] { border-color:#488f91; box-shadow:inset 0 -2px #488f91 }
.group-share,dl>div { display:grid; grid-template-columns:minmax(0,1fr) auto; gap:.26rem .65rem; margin:.55rem 0 }
.group-share i { grid-column:1/-1; height:.25rem; background:#82999b37; border-radius:2px }
.group-share b { display:block; height:100%; background:#418c91; border-radius:inherit }
strong,dd { font-variant-numeric:tabular-nums; margin:0 }
p { font-size:.9em; line-height:1.45 }
summary { cursor:pointer; padding:.65rem 0 }
</style>
