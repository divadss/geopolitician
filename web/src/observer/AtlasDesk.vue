<script setup lang="ts">
import { defineAsyncComponent, computed, ref, watch, nextTick, onUnmounted } from 'vue'
import type { World, WorldEvent, AtlasCountry, Scenario, HistoricalTransportSite } from '../api'
import { type RankedCountry, formatValue } from '../rankings'
import type { Metric } from '../map-metrics'
import MigrationReports from './MigrationReports.vue'
import { prefs, concerns, importance, priority, star, displayCountry } from './preferences'
import { modes, type Mode, type AtlasSummary } from './atlas'
import { t } from './locale'
const Finder = defineAsyncComponent(() => import('./AtlasFinder.vue'))
const Dashboard = defineAsyncComponent(() => import('./AtlasDashboard.vue'))
import Glyph from './AtlasGlyph.vue'
import Spark from './AtlasSpark.vue'

const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[]; scenario:Scenario; atlas:AtlasCountry[]; dates:string[]; snapshot:string; admin:boolean; failed:boolean; immersive:boolean; blocked:boolean }>()
const emit = defineEmits<{ inspect:[id:string, politics?:boolean]; story:[e:WorldEvent]; preset:[m:Mode]; metric:[key:Metric]; ranks:[org:string]; journal:[tab:'news'|'chronicle']; trace:[id:string]; site:[s:HistoricalTransportSite, all:HistoricalTransportSite[]]; place:[x:number,y:number]; archive:[date:string]; pause:[]; retry:[]; expand:[] }>()
const pages = { search:'Search atlas', dashboard:'World overview', modes:'Map presets', watch:'Watchlist', news:'Newsroom', timeline:'Time machine', settings:'Preferences', help:'Quick tour' }
type Page = keyof typeof pages
const page = ref<Page>('search')
const dialog = ref<HTMLDialogElement>()
const shown = ref(false)
const watched = computed(() => props.rows.filter(c=>prefs.stars.includes(c.id) || c.members?.some(m=>prefs.stars.includes(m))))
const subscribed = computed(()=>watched.value.flatMap(r=>r.members ?? [r.id]))
const pauseAt = ref(5)
const filter = ref(0)
const local = ref(false)
const index = ref(0)
const tour = ref(0)
const guide = [
  ['Explore the atlas','Use Ctrl + K to find a country, region, city or indicator. Hover over the map for a quick profile.','search'],
  ['Follow a country','Select a country and use the star next to its name. The watchlist keeps your countries on this device.','watch'],
  ['Read the news','Open a report to locate it on the map or trace the decisions that led to it.','news'],
  ['Explore history','Choose an archived date without interrupting the shared simulation. Return to live at any time.','timeline'],
] as const
const news = computed(()=>[...props.world.events].sort((a,b)=>priority(b)-priority(a)||b.date.localeCompare(a.date)))
const filtered = computed(()=>news.value.filter(e=>priority(e)>=filter.value && (!local.value || concerns(e,subscribed.value))))
const headlines = computed(()=>{
  const top = news.value.slice(0,6)
  if (!prefs.alerts || !subscribed.value.length) return top
  const alerts = news.value.filter(e=>priority(e)>=2 && concerns(e,subscribed.value)).slice(0,3)
  return [...new Set([...alerts,...top])]
})
const cursor = ref(0)
const ticker = ref<HTMLButtonElement>()
const headline = computed(()=>headlines.value[cursor.value] ?? headlines.value[0])
watch(()=>headlines.value[0]?.id,()=>{ cursor.value=0 })
const rotate = window.setInterval(()=>{
  if (prefs.reduced || prefs.saver || document.hidden || !ticker.value || ticker.value.matches(':hover,:focus') || shown.value || props.snapshot || !headlines.value.length) return
  cursor.value=(cursor.value+1)%headlines.value.length
},10000)
onUnmounted(()=>window.clearInterval(rotate))
const world2000 = computed(()=>props.scenario.id==='world-2000')
const dates = computed(()=>[...props.dates].sort())
const milestones = computed(()=>{
  const transfers = (props.world.administration ?? [])
    .filter(a=>a.sovereign && a.sovereign!==a.recognizedTerritory)
    .map(a=>({
      id:'transfer-'+a.regionId, since:a.effectiveOn,
      name:(props.atlas.flatMap(c=>c.regions).find(r=>r.id===a.regionId)?.name ?? a.regionId)+' · '+a.recognizedTerritory+' → '+a.sovereign,
    }))
  return [...props.world.constitution?.states ?? [],...props.world.constitution?.federations ?? [],...transfers]
    .sort((a,b)=>a.since.localeCompare(b.since))
})
watch(()=>props.admin, admin=>{ if (!admin) pauseAt.value=5 })
watch(()=>props.snapshot,()=>{ pauseAt.value=5; close() })
// An explicit, session-only opt-in in an authenticated live view. Skip already displayed stories.
watch(()=>props.world,(next,old)=>{
  if (!props.admin || props.snapshot || next.historical || old.historical || next.paused || old.paused || pauseAt.value===5 || next.date<=old.date) return
  if (next.events.some(e=>e.date>old.date && priority(e)>=pauseAt.value)) emit('pause')
})
function open(key:Page) {
  page.value = key
  const at = dates.value.indexOf(props.snapshot)
  index.value = at<0 ? Math.max(0,dates.value.length-1) : at
  if (key==='help') prefs.tourDone=true
  shown.value = true
  if (!dialog.value?.open) dialog.value?.showModal()
  void nextTick(()=>dialog.value?.scrollTo(0,0))
}
function close() { dialog.value?.close(); shown.value=false }
function inspect(id:string,politics=false) { close(); emit('inspect',id,politics) }
function story(e:WorldEvent){ close(); emit('story',e) }
function preset(key:Mode){ close(); emit('preset',key) }
function jump(to:string){ close(); emit('archive',to) }
defineExpose({ open })
</script>
<template>
  <div class="atlas-tools" :inert="blocked || undefined">
    <nav v-if="!immersive" class="rail" :class="{collapsed:prefs.collapsed}" aria-label="Atlas tools">
      <button class="rail-trigger" aria-label="Toggle tools" :aria-expanded="!prefs.collapsed" @click="prefs.collapsed=!prefs.collapsed"><Glyph name="menu" /></button>
      <template v-for="(label,key) of pages" :key="key">
        <button v-if="world2000 || !['dashboard','watch'].includes(key)" :class="{ invitation:key==='help' && !prefs.tourDone }" :aria-label="t(label)" :title="t(label)" @click="open(key)">
          <Glyph :name="key" /><span>{{ t(label) }}</span>
        </button>
      </template>
      <button v-if="world2000" aria-label="Open ranking table" @click="emit('ranks','')"><Glyph name="rankings" /><span>Rankings</span></button>
      <button aria-label="Focus mode" @click="emit('expand')"><Glyph name="expand" /><span>Focus mode</span></button>
    </nav>
    <button v-else class="leave-focus" aria-label="Exit focus mode" @click="emit('expand')"><Glyph name="expand" /></button>
    <button v-if="headline && !immersive && prefs.ticker" ref="ticker" class="ticker" :class="'level-'+priority(headline)" @click="story(headline)">
      <b>{{ concerns(headline,subscribed) ? '★ ' : '' }}{{ t(importance[priority(headline)]!) }}</b>
      <time>{{ headline.date }}</time><span>{{ headline.title }}</span>
    </button>
  </div>
  <Teleport to="body">
    <dialog ref="dialog" class="desk" :class="{ narrow: ['settings','search','help'].includes(page) }" aria-labelledby="desk-title" @close="shown=!!dialog?.open">
      <header>
        <div><small>Geopolitician · {{ world.date }}</small><h2 id="desk-title">{{ t(pages[page]) }}</h2></div>
        <button aria-label="Close tools" @click="close">×</button>
      </header>
      <div v-if="shown" class="desk-content">
        <Finder
          v-if="page==='search'" :key="scenario.id" :world="world" :atlas="atlas" :directory="summary?.directory" :news="news" :world-id="scenario.id" :earth="scenario.map==='earth'" :infrastructure="scenario.hasHistoricalInfrastructure"
          @inspect="inspect" @story="story" @metric="close();emit('metric',$event)" @organization="close();emit('ranks',$event)"
          @place="(x,y)=>{close();emit('place',x,y)}" @site="(s,all)=>{close();emit('site',s,all)}"
        />
        <template v-else-if="page==='dashboard' || page==='watch'">
          <button v-if="failed" @click="emit('retry')">Retry</button>
          <p v-else-if="!rows.length">Loading data…</p>
          <Dashboard v-else-if="page==='dashboard'" :summary="summary" :rows="rows" :world="world" @inspect="inspect" />
          <template v-else>
            <p v-if="!watched.length">Star a country in its overview to follow it here.</p>
            <div v-for="r of watched" :key="r.id" class="watch-row">
              <button :aria-label="t('Unfollow')+' '+r.name" @click="star(prefs.stars.includes(r.id)?r.id:r.members!.find(m=>prefs.stars.includes(m))!)">★</button>
              <button class="desk-row" @click="inspect(r.chair ?? r.id)">{{ displayCountry(r) }} <Spark :label="r.name" :values="r.history.map(h=>h.realOutputUsd)" /><small>GDP {{ formatValue(r,'growth') }}</small></button>
            </div>
            <button @click="local=true; open('news')">Watchlist reports</button>
          </template>
        </template>
        <div v-else-if="page==='modes'" class="tile-grid modes">
          <button v-for="(label,k,i) of modes" :key="k" :disabled="!world2000 && ['climate','relations','borders','energy'].includes(k)" @click="preset(k)">
            <small>{{ String(i+1).padStart(2,'0') }}</small><strong>{{ t(label) }}</strong>
          </button>
        </div>
        <template v-else-if="page==='news'">
          <div class="row-tools">
            <select v-model="filter" aria-label="Minimum importance"><option v-for="(l,i) of importance" :key="l" :value="i">{{ t(l) }} +</option></select>
            <label v-if="world2000"><input v-model="local" type="checkbox"> Watchlist only</label>
            <button v-if="world2000" @click="close();emit('journal','news')">Open journal</button>
          </div>
          <p v-if="!filtered.length">No matching dispatches.</p>
          <article v-for="e of filtered" :key="e.id" class="story" :class="'level-'+priority(e)">
            <small>{{ t(importance[priority(e)]!) }} · {{ e.countryId }} · {{ e.date }}</small>
            <MigrationReports v-if="e.reports" :reports="e.reports" @story="story" @trace="close(); emit('trace', $event)" />
            <template v-else>
              <h3>{{ e.title }}</h3><p>{{ e.explanation }}</p>
              <button @click="story(e)">Show on map</button>
              <button v-if="world2000 && e.causeId" @click="close();emit('trace',e.id)">Why did this happen?</button>
            </template>
          </article>
        </template>
        <template v-else-if="page==='timeline'">
          <p>Archived dates show the world as it was. The shared clock keeps its current setting.</p>
          <div v-if="dates.length" class="time-strip">
            <strong>{{ dates[index] }}</strong>
            <input v-model.number="index" type="range" min="0" :max="dates.length-1" aria-label="Snapshot position">
            <div class="row-tools">
              <button :disabled="!index" @click="index--">←</button><button @click="jump(dates[index]!)">View snapshot</button>
              <button :disabled="index>=dates.length-1" @click="index++">→</button>
            </div>
          </div>
          <button v-if="snapshot" @click="jump('')">Back to live</button>
          <button v-if="world2000" @click="close();emit('journal','chronicle')">Open chronicle</button>
          <h3>Changes of sovereignty</h3>
          <article v-for="m of milestones" :key="m.id" class="story">
            <small>{{ m.since }}</small><h3>{{ m.name }}</h3>
            <button v-if="dates.some(d=>d<m.since)" @click="jump(dates.filter(d=>d<m.since).at(-1)!)">Before</button>
            <button v-if="dates.some(d=>d>=m.since)" @click="jump(dates.find(d=>d>=m.since)!)">After</button>
            <button v-else-if="snapshot" @click="jump('')">Back to live</button>
          </article>
        </template>
        <div v-else-if="page==='help'" class="tour">
          <small>{{ tour+1 }} / {{ guide.length }}</small>
          <h3>{{ t(guide[tour]![0]) }}</h3>
          <p>{{ t(guide[tour]![1]) }}</p>
          <button @click="open(guide[tour]![2])">Try it</button>
          <button v-if="tour<guide.length-1" @click="tour++">Next</button>
          <button v-else @click="prefs.tourDone=true; tour=0; close()">Finish</button>
        </div>
        <div v-else class="desk-options">
          <label>Language<select v-model="prefs.language"><option value="en">English</option><option value="cs">Čeština</option></select></label>
          <label>Theme<select v-model="prefs.theme"><option value="dark">Dark</option><option value="light">Light</option></select></label>
          <label>Layout<select v-model="prefs.density"><option value="comfortable">Comfortable</option><option value="compact">Compact</option></select></label>
          <label>Text size · {{ prefs.scale }}%<input v-model.number="prefs.scale" type="range" min="95" max="125" step="5"></label>
          <label>Overview currency<select v-model="prefs.currency"><option v-for="code of ['USD','EUR','CZK','GBP','JPY']" :key="code" :disabled="code!=='USD' && !world.countries.some(c=>c.currency===code)">{{ code }}</option></select></label>
          <label>Accessible map palette<input v-model="prefs.contrast" type="checkbox"></label>
          <label>Power saving mode<input v-model="prefs.saver" type="checkbox"></label>
          <label>Reduce motion<input v-model="prefs.reduced" type="checkbox"></label>
          <label>News ticker<input v-model="prefs.ticker" type="checkbox"></label>
          <label>Prioritize watched countries<input v-model="prefs.alerts" type="checkbox"></label>
          <label v-if="admin && !snapshot && !world.historical">Pause on new reports<select v-model="pauseAt"><option :value="5">Off</option><option v-for="(l,i) of importance" :key="l" :value="i">{{ t(l) }} +</option></select></label>
          <p v-if="admin && !snapshot" class="note">Applies to the shared clock while this live tab is open.</p>
          <button @click="open('help')">Quick tour</button>
          <details><summary>Glossary</summary>
            <p>GDP measures output. Annualized GDP multiplies the last monthly figure by twelve. Real growth adjusts for prices.</p>
            <p>Year-on-year change compares the same month one year earlier. A dash indicates missing or incomparable data.</p>
          </details>
        </div>
      </div>
    </dialog>
  </Teleport>
</template>
