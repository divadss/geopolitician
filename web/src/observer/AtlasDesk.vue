<script setup lang="ts">
import { defineAsyncComponent, computed, inject, ref, watch, nextTick, onUnmounted } from 'vue'
import type { World, WorldEvent, AtlasCountry, Scenario, HistoricalTransportSite } from '../api'
import type { RankedCountry, RankingTarget } from '../rankings'
import type { AtlasTarget } from './AtlasShortcuts.vue'
import type { Metric } from '../map-metrics'
import { prefs, concerns, importance, priority, displayCountry, motionLimited } from './preferences'
import { rankingKey, type AtlasSummary } from './atlas'
import { copy } from '../folio'
import { t } from './locale'
const Shortcuts = defineAsyncComponent(() => import('./AtlasShortcuts.vue'))
const Settings = defineAsyncComponent(() => import('./AtlasSettings.vue'))
const Archive = defineAsyncComponent(() => import('./AtlasArchive.vue'))
const Finder = defineAsyncComponent(() => import('./AtlasFinder.vue'))
const Dashboard = defineAsyncComponent(() => import('./AtlasDashboard.vue'))
import Glyph from './AtlasGlyph.vue'
const Watchlist = defineAsyncComponent(() => import('./AtlasWatchlist.vue'))

const props = defineProps<{ world:World; summary?:AtlasSummary; rows:RankedCountry[]; subscribed:string[]; recent:string[]; scenario:Scenario; atlas:AtlasCountry[]; dates:string[]; snapshot:string; signed:boolean; admin:boolean; failed:boolean; immersive:boolean; blocked:boolean; panel:boolean; quiet?:boolean }>()
const emit = defineEmits<{ inspect:[id:string, politics?:boolean]; story:[e:WorldEvent]; layers:[]; events:[watched:boolean]; metric:[key:Metric]; ranks:[target:RankingTarget]; journal:[tab:'news'|'chronicle']; trace:[id:string]; site:[s:HistoricalTransportSite, all:HistoricalTransportSite[]]; place:[x:number,y:number]; archive:[date:string]; play:[]; pause:[]; retry:[]; expand:[]; jump:[target:AtlasTarget] }>()
const pages = { search:'Search atlas', dashboard:'World overview', modes:'Map layers', watch:'Watchlist', news:'Events', timeline:'Time machine', settings:'Preferences', help:'Quick tour' }
type Page = keyof typeof pages | 'shortcuts'
const page = ref<Page>('search')
const keyboardTitle = computed(() => copy('Keyboard shortcuts','Klávesové zkratky'))
const liveControls = computed(() => props.admin && !props.snapshot && !props.world.historical)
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
const world2000 = computed(()=>props.scenario.id==='world-2000')
const tour = ref(0)
type TourAction = 'search' | 'watch' | 'rankings' | 'news' | 'timeline' | 'office'
const guide = computed(() => {
  const steps = [
    { action:'search', label:copy('Search','Hledat'), title:t('Explore the atlas'),
      hint:t(compactGuide.value ? 'Tap the magnifying glass to find a country, region, city or indicator.' :
        'Use the magnifying glass or Ctrl + K to find a country, region, city or indicator.') },
    { action:'watch', label:copy('Follow','Sledovat'), title:t('Follow a country'),
      hint:t('Select a country and use the star next to its name. The watchlist keeps your countries on this device.') },
    { action:'rankings', label:copy('Compare','Porovnat'), title:t('World rankings'),
      hint:copy('Choose an indicator, mark two to five countries and select “Compare selected” to see their figures side by side.',
        'Zvolte ukazatel, označte dva až pět států a stiskněte „Porovnat vybrané“. Uvidíte jejich údaje vedle sebe.'),
      button:copy('Open rankings','Otevřít žebříčky') },
    { action:'news', label:copy('News','Zprávy'), title:t('Read the news'),
      hint:t('Open a report to locate it on the map or trace the decisions that led to it.') },
    { action:'timeline', label:copy('Archive','Archiv'), title:t('Explore history'),
      hint:t('Choose an archived date without interrupting the shared simulation. Return to live at any time.') },
    { action:'office', label:copy('Play','Hrát'), title:copy('Enter government','Vstup do vlády'),
      hint:props.snapshot ? copy('This is a saved date. Return to the live world to take office or open your government.',
        'Prohlížíte si uložený stav. Do funkce můžete nastoupit a vládu spravovat v živé hře.') :
        props.signed ? copy('In My state, compare the cost of founding a state and taking office. If you already govern, this opens your office. Browsing costs no credits.',
          'V okně Můj stát si zdarma porovnáte ceny založení státu a převzetí funkce. Pokud už vládnete, otevře se vaše kancelář.') :
          copy('Guests can explore the atlas and compare countries. Sign in, then open My state to found a state or take office in an existing one.',
            'Jako host můžete zkoumat atlas a porovnávat země. Po přihlášení otevřete Můj stát. Tam můžete založit stát nebo převzít funkci v některé zemi.'),
      button:props.snapshot ? copy('Return to live','Zpět do živé hry') : t(props.signed ? 'My state' : 'Sign in') },
  ] satisfies { action:TourAction; label:string; title:string; hint:string; button?:string }[]
  return steps.filter(step => world2000.value || !['watch','rankings','office'].includes(step.action))
})
const currentStep = computed(() => guide.value[tour.value]!)
function tryStep() {
  const { action } = currentStep.value
  if (action === 'office') {
    // Entering the office, looking at prices and signing in are separate choices.
    tour.value = 0
    close()
    if (props.snapshot) emit('archive','')
    else emit('play')
    return
  }
  trying.value = true
  if (action === 'rankings') ranks({})
  else open(action)
}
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
  if (motionLimited.value || document.hidden || !ticker.value || ticker.value.matches(':hover,:focus') || shown.value || props.snapshot || !headlines.value.length) return
  cursor.value=(cursor.value+1)%headlines.value.length
},10000)
onUnmounted(()=>window.clearInterval(rotate))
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
  if (key === 'help') {
    trying.value = false
    prefs.tourDone = true
    if (tour.value >= guide.value.length) tour.value = 0
  }
  page.value = key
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
    <dialog ref="dialog" class="desk" :class="{ 'tour-desk':page==='help', narrow: page==='help' || page==='shortcuts', 'key-desk':page==='shortcuts', 'time-desk': page==='timeline', 'finder-desk': page==='search', 'watch-desk':page==='watch' }" aria-labelledby="desk-title" @close="shown=!!dialog?.open">
      <header role="none">
        <div><small>Geopolitician<template v-if="snapshot"> · {{ world.date }}</template></small><h2 id="desk-title">{{ page==='shortcuts' ? keyboardTitle : t(pages[page]) }}</h2></div>
        <button aria-label="Close tools" @click="close">×</button>
      </header>
      <div v-if="shown" class="desk-content">
        <button v-if="trying && page!=='shortcuts'" class="resume-tour" @click="continueTour"><Glyph name="help" />Continue tour</button>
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
        <Archive
          v-else-if="page==='timeline'" :world="world" :atlas="atlas" :dates="dates" :snapshot="snapshot"
          :chronicle="world2000" @jump="jump" @journal="close();emit('journal','chronicle')"
        />
        <div v-else-if="page==='help'" class="tour">
          <nav :aria-label="copy('Tour steps','Kroky průvodce')">
            <button
              v-for="(step,i) of guide" :key="step.action" :aria-current="tour===i ? 'step':undefined"
              :title="step.title" @click="tour=i"
            >
              <Glyph :name="step.action" /><span>{{ step.label }}</span>
            </button>
          </nav>
          <div class="tour-step" aria-live="polite" aria-atomic="true">
            <small>{{ copy('Step','Krok') }} {{ tour+1 }} / {{ guide.length }}</small>
            <!-- Share the same grid cell so the longest step reserves its space.
                 The back, next and close buttons then stay under the pointer. -->
            <div class="tour-copy">
              <div v-for="(step,i) of guide" :key="step.action" :aria-hidden="i!==tour">
                <h3>{{ step.title }}</h3>
                <p>{{ step.hint }}</p>
              </div>
            </div>
          </div>
          <div class="tour-actions">
            <button :disabled="!tour" @click="tour--">Previous</button>
            <button class="primary" @click="tryStep">{{ currentStep.button ?? t('Try it') }}</button>
            <button v-if="tour<guide.length-1" @click="tour++">Next</button>
            <button v-else @click="tour=0; close()">Finish</button>
          </div>
        </div>
        <Shortcuts
          v-else-if="page==='shortcuts'" :panel="panel" :clock="liveControls" :shortcut="searchShortcut"
          @jump="close(); emit('jump',$event)" @search="open('search')"
        />
        <Settings v-else v-model:pause-at="pauseAt" :clock="liveControls" :world="world" @guide="open('help')" @shortcuts="open('shortcuts')" />
      </div>
    </dialog>
  </Teleport>
</template>
