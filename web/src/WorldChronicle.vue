<script setup lang="ts">
import EventStamp from './visual/EventStamp.vue'
import {copy} from './folio'
import { reportText } from './observer/reports'
import { displayCountry } from './observer/preferences'
import { computed, ref, shallowRef, watch } from 'vue'
import { request, type Country, type WorldEvent } from './api'

const props = defineProps<{
  worldId: string; snapshot: string; countries: Country[]; selected: string; date: string; opening: string; revision: number
}>()
const emit = defineEmits<{ open: [event: WorldEvent]; trace: [id: string] }>()
interface Chronicle {
  from: string; through: string; total: number; pageSize: number; highlights: WorldEvent[]; annual?:WorldEvent[]
  sections: { name: string; count: number }[]; items: WorldEvent[]
}
const latest = computed(() => Number(props.date.slice(0, 4)))
const years = computed(() => Array.from({ length: latest.value - Number(props.opening.slice(0, 4)) + 1 }, (_, i) => latest.value - i))
const year = ref(latest.value)
const local = ref(false)
const section = ref('')
const page = ref(0)
const list = ref(false)
const data = shallowRef<Chronicle>()
const failed = ref(false)
const retry = ref(0)
const names = computed(() => new Map(props.countries.map(c => [c.id, displayCountry(c)])))
watch([year, local, () => props.selected], () => { section.value = '' })
watch([year, local, section, () => props.selected], () => { page.value = 0 })
watch([year, local, section, page, retry, () => props.selected, () => props.revision], async (_, __, cleanup) => {
  const controller = new AbortController()
  cleanup(() => controller.abort())
  const params = new URLSearchParams({ year: String(year.value), page: String(page.value) })
  if (local.value) params.set('country', props.selected)
  if (props.snapshot) params.set('date', props.snapshot)
  if (section.value) params.set('section', section.value)
  data.value = undefined
  failed.value = false
  try {
    const next = await request<Chronicle>('/' + encodeURIComponent(props.worldId) + '/chronicle?' + params, { signal: controller.signal })
    if (!controller.signal.aborted) data.value = next
  } catch {
    if (!controller.signal.aborted) failed.value = true
  }
}, { immediate: true })
</script>

<template>
  <section aria-label="World chronicle">
    <div class="tools">
      <select v-model="year" aria-label="Chronicle year"><option v-for="y of years" :key="y" :value="y">{{ y }}</option></select>
      <label><input v-model="local" type="checkbox"> Only {{ names.get(selected) }}</label>
      <button :aria-pressed="!list" @click="list = false">Monthly highlights</button>
      <button :aria-pressed="list" @click="list = true">All major events</button>
    </div>
    <p v-if="failed" role="alert">Could not load the chronicle. <button @click="retry++">Retry</button></p>
    <p v-else-if="!data" role="status">Reading the archive…</p>
    <template v-else>
      <h3>{{ local ? names.get(selected) : 'World' }} · {{ year }}</h3>
      <div v-if="data.sections.length" class="folio">
        <b>{{ copy('Year in review','Přehled roku') }}</b>
        <div v-for="s of data.sections.slice().sort((a,b)=>b.count-a.count).slice(0,3)" :key="s.name">
          <div class="line"><span>{{ s.name }}</span><strong>{{ s.count }}</strong></div>
          <span class="bar"><i :style="{width:100*s.count/Math.max(1,data.total)+'%'}" /></span>
        </div>
      </div>
      <details v-if="data.annual?.length">
        <summary>{{ copy('Yearbook by topic','Ročenka podle témat') }} · {{ year }}</summary>
        <button v-for="r of data.annual" :key="r.id" class="desk-row" @click="emit('trace',r.id)">{{ r.date }} · {{ r.title }}</button>
      </details>
      <p>{{ data.total }} events through {{ data.through }} · {{ list ? 'Latest first' : 'Highest-impact story each month' }}</p>
      <div v-if="data.sections.length" class="tools">
        <button :aria-pressed="!section" @click="section = ''">All topics</button>
        <button v-for="s of data.sections" :key="s.name" :aria-pressed="section === s.name" @click="section = s.name">
          {{ s.name }} · {{ s.count }}
        </button>
      </div>
      <p v-if="!data.total">No major events were recorded for this selection.</p>
      <template v-else>
        <div v-if="list && data.total > data.pageSize" class="tools">
          <button :disabled="page === 0" @click="page--">Previous</button>
          {{ page + 1 }} / {{ Math.ceil(data.total / data.pageSize) }}
          <button :disabled="(page + 1) * data.pageSize >= data.total" @click="page++">Next</button>
        </div>
        <article v-for="story in list ? data.items : data.highlights" :key="story.id">
          <time><EventStamp :kind="story.type" /> {{ story.date }}</time>
          <div>
            <small>{{ names.get(story.countryId) ?? 'World' }}<template v-if="story.partnerCountryId"> · {{ names.get(story.partnerCountryId) }}</template></small>
            <h4><button @click="emit('open', story)">{{ story.title }}</button></h4>
            <p>{{ reportText(story.explanation) }}</p>
            <button v-if="story.causeId" @click="emit('trace', story.id)">Trace decisions</button>
          </div>
        </article>
      </template>
    </template>
  </section>
</template>

<style scoped>
.tools { display: flex; flex-wrap: wrap; align-items: center; gap: 7px; margin: 12px 0; }
button[aria-pressed=true] { color: var(--mint); background: var(--hover); border-color: var(--mint); }
article { display: grid; grid-template-columns: 90px 1fr; gap: 12px; padding: 14px 0; border-top: 1px solid var(--line); }
h4 { margin: 0; }
h4 button { background: transparent; padding: 0; border: 0; font-size: 17px; font-weight: 600; text-align: left; }
time { color: var(--gold); }
small { color: var(--mint); }
p { color: var(--muted); margin-bottom: 8px; }
@media (max-width: 520px) { article { grid-template-columns: 1fr; gap: 3px; } }
</style>
