<script setup lang="ts">
import { defineAsyncComponent, computed, inject, ref, watch, nextTick, onUnmounted } from 'vue'
import type { World, WorldEvent, AtlasCountry, Scenario, HistoricalTransportSite } from '../api'
import type { RankedCountry, RankingTarget } from '../rankings'
import type { Metric } from '../map-metrics'
import { prefs, concerns, importance, priority, displayCountry } from './preferences'
import { rankingKey, type AtlasSummary } from './atlas'
import { t } from './locale'
const Finder = defineAsyncComponent(() => import('./AtlasFinder.vue'))
const Dashboard = defineAsyncComponent(() => import('./AtlasDashboard.vue'))
import Glyph from './AtlasGlyph.vue'
const Watchlist = defineAsyncComponent(() => import('./AtlasWatchlist.vue'))

const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[]; subscribed:string[]; recent:string[]; scenario:Scenario; atlas:AtlasCountry[]; dates:string[]; snapshot:string; admin:boolean; failed:boolean; immersive:boolean; blocked:boolean; quiet?:boolean }>()
const emit = defineEmits<{ inspect:[id:string, politics?:boolean]; story:[e:WorldEvent]; layers:[]; events:[watched:boolean]; metric:[key:Metric]; ranks:[target:RankingTarget]; journal:[tab:'news'|'chronicle']; trace:[id:string]; site:[s:HistoricalTransportSite, all:HistoricalTransportSite[]]; place:[x:number,y:number]; archive:[date:string]; pause:[]; retry:[]; expand:[] }>()
const pages = { search:'Search atlas', dashboard:'World overview', modes:'Map layers', watch:'Watchlist', news:'Events', timeline:'Time machine', settings:'Preferences', help:'Quick tour' }
type Page = keyof typeof pages
const page = ref<Page>('search')
const dialog = ref<HTMLDialogElement>()
const shown = ref(false)
const { deskOpen } = inject(rankingKey)!
watch(() => shown.value && ['dashboard', 'watch', 'search'].includes(page.value), open => { deskOpen.value = open })
onUnmounted(() => { deskOpen.value = false })
const pauseAt = ref(5)
const trying = ref(false)
const compactViewport = matchMedia('(max-width:960px),(max-height:680px)')
const compactGuide = ref(compactViewport.matches)
const compactExpanded = ref(false)
const rail = ref<HTMLElement>()
const toolButton = ref<HTMLButtonElement>()
const collapsed = computed(() => compactGuide.value ? !compactExpanded.value : prefs.collapsed)
const searchShortcut = /Mac|iPhone|iPad/.test(navigator.platform) ? '⌘ K' : 'Ctrl K'
function updateTools() {
  compactGuide.value = compactViewport.matches
  compactExpanded.value = false
}
function toggleTools() {
  if (compactGuide.value) compactExpanded.value = !compactExpanded.value
  else prefs.collapsed = !prefs.collapsed
}
watch(compactExpanded, (open, _, cleanup) => {
  if (!open) return
  const closeOutside = (event: Event) => {
    if (event.target instanceof Node && !rail.value?.contains(event.target)) compactExpanded.value = false
  }
  document.addEventListener('pointerdown', closeOutside)
  document.addEventListener('focusin', closeOutside)
  cleanup(() => {
    document.removeEventListener('pointerdown', closeOutside)
    document.removeEventListener('focusin', closeOutside)
  })
})
function dismissTools(event: KeyboardEvent) {
  if (!compactExpanded.value) return
  event.stopPropagation()
  compactExpanded.value = false
  toolButton.value?.focus()
}
compactViewport.addEventListener('change', updateTools)
onUnmounted(() => compactViewport.removeEventListener('change', updateTools))
const index = ref(0)
const tour = ref(0)
const guideSteps = [
  ['Explore the atlas','Use the magnifying glass or Ctrl + K to find a country, region, city or indicator.','search'],
  ['Follow a country','Select a country and use the star next to its name. The watchlist keeps your countries on this device.','watch'],
  ['Read the news','Open a report to locate it on the map or trace the decisions that led to it.','news'],
  ['Explore history','Choose an archived date without interrupting the shared simulation. Return to live at any time.','timeline'],
] as const
const guide = computed(() => guideSteps.filter(step => step[2] !== 'watch' || world2000.value))
const news = computed(()=>[...props.world.events].sort((a,b)=>priority(b)-priority(a)||b.date.localeCompare(a.date)))
const headlines = computed(()=>{
  const top = news.value.slice(0,6)
  if (!prefs.alerts || !props.subscribed.length) return top
  const alerts = news.value.filter(e=>priority(e)>=2 && concerns(e,props.subscribed)).slice(0,3)
  return [...new Set([...alerts,...top])]
})
const cursor = ref(0)
const ticker = ref<HTMLButtonElement>()
const headline = computed(()=>headlines.value[cursor.value] ?? headlines.value[0])
const headlineText = computed(() => {
  const event = headline.value
  if (!event) return ''
  const country = props.atlas.find(c => c.id === event.countryId)
  return country ? displayCountry(country) + ' · ' + t(event.title) : t(event.title)
})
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
  compactExpanded.value = false
  if (key === 'modes') { close(); emit('layers'); return }
  if (key === 'news') { close(); emit('events',false); return }
  if (key === 'help') trying.value = false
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
function ranks(target:RankingTarget){ close(); emit('ranks',target) }
function story(e:WorldEvent){ close(); emit('story',e) }
function jump(to:string){ close(); emit('archive',to) }
const pauseLevel = computed(() => pauseAt.value === 5 ? '' : importance[pauseAt.value])
function continueTour() {
  if (tour.value < guide.value.length-1) tour.value++
  open('help')
}
defineExpose({ open, pauseLevel })
</script>
<template>
  <div v-if="!quiet" class="atlas-tools" :inert="blocked || undefined">
    <nav v-if="!immersive" ref="rail" class="rail" :class="{ collapsed }" aria-label="Atlas tools" @keydown.esc="dismissTools">
      <button
        ref="toolButton" class="rail-trigger" aria-label="Toggle tools" aria-controls="atlas-tools-list"
        :aria-expanded="!collapsed" :title="t('Toggle tools')" @click="toggleTools"
      ><Glyph :name="compactExpanded ? 'close' : 'menu'" /></button>
      <Teleport to="#atlas-search" :disabled="compactGuide">
        <button
          class="rail-search" aria-haspopup="dialog" aria-keyshortcuts="Control+k Meta+k"
          :aria-label="t('Search atlas')" :title="t('Search atlas') + ' · ' + searchShortcut" @click="open('search')"
        >
          <Glyph name="search" />
          <span>Search atlas</span>
          <kbd v-if="!compactGuide">{{ searchShortcut }}</kbd>
        </button>
      </Teleport>
      <div id="atlas-tools-list" class="rail-pages">
        <button v-if="trying" class="rail-continue" aria-label="Continue tour" @click="continueTour"><Glyph name="help" /><span>Continue tour</span></button>
        <template v-for="(label,key) of pages" :key="key">
          <button v-if="key!=='news' && key!=='modes' && key!=='search' && !(key==='help' && trying) && (world2000 || !['dashboard','watch'].includes(key))" :class="{ invitation:key==='help' && !prefs.tourDone }" :aria-label="t(label)" :title="t(label)" @click="open(key)">
            <Glyph :name="key" /><span>{{ t(label) }}</span>
          </button>
        </template>
        <button aria-label="Focus mode" @click="compactExpanded=false;emit('expand')"><Glyph name="expand" /><span>Focus mode</span></button>
      </div>
    </nav>
    <small v-if="immersive && snapshot" class="focus-date">{{ t('Snapshot') }} · {{ snapshot }}</small>
    <button v-if="immersive" class="leave-focus" aria-label="Exit focus mode" @click="emit('expand')"><Glyph name="expand" /></button>
    <Teleport defer to="#atlas-headlines">
      <button
        v-if="headline && !immersive && !snapshot && prefs.ticker" ref="ticker" class="ticker"
        :class="'level-'+priority(headline)" :title="t(headline.date) + ' · ' + headlineText" @click="story(headline)"
      >
        <b>{{ concerns(headline,subscribed) ? '★ ' : '' }}{{ t(importance[priority(headline)]!) }}</b>
        <span>{{ headlineText }}</span>
      </button>
    </Teleport>
  </div>
  <Teleport to="body">
    <dialog ref="dialog" class="desk" :class="{ narrow: ['settings','help'].includes(page), 'finder-desk': page==='search', 'watch-desk':page==='watch' }" aria-labelledby="desk-title" @close="shown=!!dialog?.open">
      <header>
        <div><small>Geopolitician<template v-if="snapshot"> · {{ world.date }}</template></small><h2 id="desk-title">{{ t(pages[page]) }}</h2></div>
        <button aria-label="Close tools" @click="close">×</button>
      </header>
      <div v-if="shown" class="desk-content">
        <button v-if="trying" @click="continueTour">← Continue tour</button>
        <Finder
          v-if="page==='search'"
          :key="scenario.id" :scenario="scenario" :world="world" :atlas="atlas" :recent="recent" :directory="summary?.directory" :news="news" :world-id="scenario.id" :earth="scenario.map==='earth'" :infrastructure="scenario.hasHistoricalInfrastructure"
          @inspect="inspect" @story="story" @metric="close();emit('metric',$event)" @organization="ranks({organization:$event})"
          @place="(x,y)=>{close();emit('place',x,y)}" @site="(s,all)=>{close();emit('site',s,all)}"
        />
        <template v-else-if="page==='dashboard' || page==='watch'">
          <button v-if="failed" @click="emit('retry')">Retry</button>
          <p v-else-if="!rows.length">Loading data…</p>
          <Dashboard v-else-if="page==='dashboard'" :summary="summary" :rows="rows" :world="world" @inspect="inspect" @ranks="ranks" />
          <Watchlist v-else :rows="rows" @inspect="inspect" @events="close();emit('events',true)" @ranks="ranks" />
        </template>
        <template v-else-if="page==='timeline'">
          <p>Archived dates show the world as it was. The shared clock keeps its current setting.</p>
          <div v-if="dates.length" class="time-strip">
            <strong>{{ dates[index] }}</strong>
            <input v-if="dates.length>1" v-model.number="index" type="range" min="0" :max="dates.length-1" aria-label="Snapshot position">
            <div class="row-tools">
              <button v-if="dates.length>1" :disabled="!index" @click="index--">←</button><button @click="jump(dates[index]!)">View snapshot</button>
              <button v-if="dates.length>1" :disabled="index>=dates.length-1" @click="index++">→</button>
            </div>
          </div>
          <button v-if="snapshot" @click="jump('')">Back to live</button>
          <button v-if="world2000" @click="close();emit('journal','chronicle')">Open chronicle</button>
          <h3>Changes of sovereignty</h3>
          <article v-for="m of milestones" :key="m.id" class="story">
            <small>{{ m.since }}</small><h3>{{ displayCountry(m) }}</h3>
            <button v-if="dates.some(d=>d<m.since)" @click="jump(dates.filter(d=>d<m.since).at(-1)!)">Before</button>
            <button v-if="dates.some(d=>d>=m.since)" @click="jump(dates.find(d=>d>=m.since)!)">After</button>
            <button v-else-if="snapshot" @click="jump('')">Back to live</button>
          </article>
        </template>
        <div v-else-if="page==='help'" class="tour">
          <small>{{ tour+1 }} / {{ guide.length }}</small>
          <h3>{{ t(guide[tour]![0]) }}</h3>
          <p>{{ t(guide[tour]![2]==='search' && compactGuide ? 'Tap the magnifying glass to find a country, region, city or indicator.' : guide[tour]![1]) }}</p>
          <button @click="trying=true; open(guide[tour]![2])">Try it</button>
          <button v-if="tour<guide.length-1" @click="tour++">Next</button>
          <button v-else @click="prefs.tourDone=true; tour=0; close()">Finish</button>
        </div>
        <div v-else class="desk-options">
          <h3>Appearance</h3>
          <label>Language<select v-model="prefs.language"><option value="en">English</option><option value="cs">Čeština</option></select></label>
          <label>Theme<select v-model="prefs.theme"><option value="dark">Dark</option><option value="light">Light</option></select></label>
          <label>Layout<select v-model="prefs.density"><option value="comfortable">Comfortable</option><option value="compact">Compact</option></select></label>
          <label>Text size · {{ prefs.scale }}%<input v-model.number="prefs.scale" type="range" min="95" max="125" step="5"></label>
          <label>Overview currency<select v-model="prefs.currency"><option v-for="code of ['USD','EUR','CZK','GBP','JPY']" :key="code" :disabled="code!=='USD' && !world.countries.some(c=>c.currency===code)">{{ code }}</option></select></label>
          <h3>Map</h3>
          <label>Accessible map palette<input v-model="prefs.contrast" type="checkbox"></label>
          <label>Power saving mode<input v-model="prefs.saver" type="checkbox"></label>
          <label>Reduce motion<input v-model="prefs.reduced" type="checkbox"></label>
          <h3>Notifications</h3>
          <label>News ticker<input v-model="prefs.ticker" type="checkbox"></label>
          <label>Prioritize watched countries<input v-model="prefs.alerts" type="checkbox"></label>
          <h3 v-if="admin && !snapshot && !world.historical">Shared time</h3>
          <label v-if="admin && !snapshot && !world.historical">Pause on new reports<select v-model="pauseAt"><option :value="5">Off</option><option v-for="(l,i) of importance" :key="l" :value="i">{{ t(l) }} +</option></select></label>
          <p v-if="admin && !snapshot" class="note">Applies to the shared clock while this live tab is open.</p>
          <button @click="open('help')">Quick tour</button>
          <details><summary>Glossary</summary>
            <p>GDP measures output. Annualized GDP multiplies the last monthly figure by twelve. Real growth adjusts for prices.</p>
            <p>Year-on-year change compares the same month one year earlier.</p>
          </details>
        </div>
      </div>
    </dialog>
  </Teleport>
</template>
