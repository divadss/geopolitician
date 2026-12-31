<script lang="ts">
export type NewsScope = 'all' | 'return' | 'foreign' | 'watched' | 'local' | 'saved' | 'major' | 'conflicts'
</script>
<script setup lang="ts">
import { computed, ref } from 'vue'
import { copy } from './folio'
import { dateFormat } from './format'
import { t } from './observer/locale'
import Glyph from './observer/AtlasGlyph.vue'

const props = defineProps<{
  edition: { opening: string; date: string; from: string; through: string; total: number; countries: number; pageSize: number; sections: { name: string; count: number }[] }
  country: string; saved: number; previous: string; busy: boolean
  topics: { type:string; title:string }[]
  tracked: { id:string; title:string }[]
}>()
const scope = defineModel<NewsScope>('scope', { required:true })
const days = defineModel<number>('days', { required:true })
const through = defineModel<string>('through', { required:true })
const section = defineModel<string>('section', { required:true })
const newest = defineModel<boolean>('newest', { required:true })
const page = defineModel<number>('page', { required:true })
const topic = defineModel<string>('topic', { required:true })
const war = defineModel<string>('war', { required:true })
const expanded = ref(false)
const count = computed(() => Math.ceil(props.edition.total / props.edition.pageSize))
const shortDate = dateFormat({ day:'numeric', month:'short', year:'numeric', timeZone:'UTC' })
const printed = (date:string) => shortDate.format(new Date(date))
const filtered = computed(() => !!(scope.value !== 'all' || topic.value || section.value || through.value || newest.value || days.value !== 7))
const scopes = computed(() => ({
  all:copy('Edition','Vydání'), local:props.country, foreign:copy('Abroad','Zahraničí'),
  watched:t('Watchlist'), major:copy('Major','Významné'), saved:copy('Saved','Uložené')+' · '+props.saved,
}))
const selectedScope = computed(() => {
  if (scope.value === 'conflicts') return copy('Followed wars','Sledované války')
  if (scope.value === 'return') return copy('Since your visit','Od poslední návštěvy')
  return scopes.value[scope.value]
})
function jump(event:Event) {
  const field = event.target as HTMLInputElement
  const next = Number.isInteger(field.valueAsNumber)
    ? Math.max(1, Math.min(count.value, field.valueAsNumber))
    : page.value + 1
  field.value = String(next)
  page.value = next - 1
}
function endDate(event:Event) {
  const field = event.target as HTMLInputElement
  if (!field.validity.valid) {
    field.value = through.value || props.edition.date
    return
  }
  if (!field.value) field.value = props.edition.date
  through.value = field.value === props.edition.date ? '' : field.value
}
function reset() {
  scope.value = 'all'
  through.value = section.value = war.value = topic.value = ''
  days.value = 7
  newest.value = false
  page.value = 0
}
</script>

<template>
  <div class="issue-tools" :class="{ expanded }">
    <div class="issue-summary">
      <div role="status">
        <b v-if="scope !== 'all'">{{ selectedScope }}{{ scope === 'saved' ? '' : ' · ' }}</b>
        <template v-if="scope !== 'saved'">
          <time :datetime="edition.from">{{ printed(edition.from) }}</time>
          <template v-if="edition.from !== edition.through"> – <time :datetime="edition.through">{{ printed(edition.through) }}</time></template>
          <span>{{ edition.total }} stories · {{ edition.countries }} countries</span>
        </template>
      </div>
      <button
        type="button" class="issue-toggle" :aria-expanded="expanded" aria-controls="issue-options"
        @click="expanded = !expanded"
      >
        <Glyph name="settings" />{{ copy('Filters','Filtry') }}<b v-if="filtered" aria-hidden="true">•</b>
      </button>
    </div>
    <div v-if="scope !== 'saved'" class="issue-page">
      <select v-model="section" :aria-label="copy('News section','Rubrika')" data-native-picker>
        <option value="">{{ copy('All sections','Všechny rubriky') }}</option>
        <option v-if="section && !edition.sections.some(s => s.name === section)" :value="section">{{ t(section) }} · 0</option>
        <option v-for="s in edition.sections" :key="s.name" :value="s.name">{{ t(s.name) }} · {{ s.count }}</option>
      </select>
      <div v-if="count > 1" class="issue-jump">
        <button type="button" :disabled="busy || page === 0" :aria-label="copy('Previous page','Předchozí stránka')" @click="page--"><Glyph name="last" /></button>
        <input
          type="number" inputmode="numeric" min="1" :max="count" :value="page + 1" :disabled="busy"
          :aria-label="copy('Edition page','Stránka vydání')" @focus="($event.target as HTMLInputElement).select()"
          @change="jump" @keydown.enter.prevent="($event.target as HTMLInputElement).blur()"
        >
        <span>/ {{ count }}</span>
        <button type="button" :disabled="busy || page + 1 >= count" :aria-label="copy('Next page','Další stránka')" @click="page++"><Glyph name="last" /></button>
      </div>
    </div>
    <div id="issue-options">
      <nav class="reading" :aria-label="copy('News selection', 'Výběr zpráv')">
        <button v-for="(label,key) in scopes" :key="key" :aria-pressed="scope === key" @click="scope = key">{{ label }}</button>
        <button v-if="previous && previous < edition.date" :aria-pressed="scope === 'return'" @click="through='';scope='return'">
          {{ copy('Since your visit','Od poslední návštěvy') }} · {{ printed(previous) }}
        </button>
        <button v-if="tracked.length" :aria-pressed="scope === 'conflicts'" @click="scope='conflicts'">{{ copy('Followed wars','Sledované války') }}</button>
      </nav>
      <div class="edition-date">
        <template v-if="scope !== 'saved'">
          <template v-if="scope !== 'return'">
            <select v-model="days" aria-label="Edition length">
              <option :value="1">Daily</option><option :value="7">Weekly</option><option :value="31">31 days</option>
            </select>
            <label>Edition ending
              <input type="date" :value="through || edition.date" :min="edition.opening" :max="edition.date" @change="endDate">
            </label>
          </template>
          <select v-model="newest" :aria-label="copy('Story order','Pořadí zpráv')">
            <option :value="false">{{ copy('Most important','Dle významu') }}</option>
            <option :value="true">{{ copy('Newest first','Od nejnovějších') }}</option>
          </select>
          <select v-if="topics.length" v-model="topic" :aria-label="copy('Followed topics','Sledovaná témata')">
            <option value="">{{ copy('All topics','Všechna témata') }}</option>
            <option v-for="s in topics" :key="s.type" :value="s.type">{{ s.title }}</option>
          </select>
          <select v-if="scope === 'conflicts'" v-model="war" :aria-label="t('Conflict filter')">
            <option value="">{{ t('World conflicts') }}</option><option v-for="w in tracked" :key="w.id" :value="w.id">{{ w.title }}</option>
          </select>
        </template>
        <button v-if="filtered" class="text-button" @click="reset">{{ copy('Reset filters','Výchozí filtry') }}</button>
      </div>
    </div>
  </div>
</template>

<style scoped>
.issue-tools { display:grid; grid-template-columns:minmax(0,1fr) max-content; align-items:center; gap:8px 14px; padding:2px 0 10px; border-bottom:1px solid var(--text) }
.issue-summary,.issue-page,.issue-jump,.reading,.edition-date,.edition-date label,.issue-toggle { display:flex; gap:6px; align-items:center; min-width:0 }
.issue-tools svg { width:16px; height:16px; flex:none }
.issue-summary { justify-content:space-between; color:var(--text); font-size:var(--copy,14px) }
.issue-summary span { display:inline-block; margin-inline-start:10px; color:var(--muted); font-size:var(--caption,12px) }
.issue-tools .issue-toggle { display:none }
.issue-tools .issue-toggle b { color:var(--mint) }
.issue-toggle[aria-expanded=true] { border-color:var(--mint); color:var(--mint) }
.issue-tools :is(button,input,select) { min-width:0; max-width:100%; min-height:36px; font-size:14px }
.issue-tools :is(input,select) { border:1px solid var(--line); background:var(--raised); padding:5px 7px; color:var(--text) }
.issue-page select { flex:1; width:200px }
.issue-jump { gap:3px; flex:none; font-variant-numeric:tabular-nums }
.issue-jump button { min-width:34px; padding:4px; display:grid; place-items:center }
.issue-jump button:last-child svg { transform:rotate(180deg) }
.issue-jump input { appearance:textfield; width:46px; text-align:center; font-variant-numeric:tabular-nums; padding:4px }
.issue-jump input::-webkit-inner-spin-button { appearance:none }
.issue-jump span { color:var(--muted); font-size:13px; white-space:nowrap; padding-right:4px }
#issue-options { grid-column:1 / -1; display:flex; justify-content:space-between; gap:8px; align-items:center; flex-wrap:wrap }
.reading,.edition-date { flex-wrap:wrap; gap:4px }
.reading button { white-space:normal; padding:5px 8px; line-height:1.25; background:none; border-color:transparent }
.reading button:hover { background:var(--hover) }
.reading button[aria-pressed=true] { font-weight:600; color:var(--mint); background:var(--raised); border-color:var(--line); box-shadow:inset 0 -2px currentColor }
.edition-date label { font-size:14px; color:var(--muted) }
.edition-date select { max-width:min(100%,230px) }
@media (max-width:860px), (max-height:480px) {
  .issue-tools { grid-template-columns:1fr 1fr; gap:5px; padding-top:0 }
  .issue-summary { align-items:center; justify-content:flex-start; font-size:13px; line-height:1.3 }
  .issue-summary span { display:block; font-size:12px; margin:2px 0 0 }
  .issue-tools .issue-toggle { display:flex; padding:4px 8px; flex:none; margin-inline-start:auto }
  .issue-tools:not(.expanded) #issue-options { display:none }
  #issue-options { padding-top:6px; border-top:1px solid var(--line) }
  .reading { flex:1 1 100%; display:grid; grid-template-columns:repeat(3,minmax(0,1fr)) }
  .reading button { font-size:13px; padding:4px; border-color:var(--line) }
  .edition-date { width:100%; gap:5px }
  .edition-date select,.edition-date label { flex:1 1 auto; max-width:100% }
  .edition-date input { flex:1 }
  .issue-tools :is(button,input,select) { min-height:40px }
  .issue-tools :is(select,input) { font-size:16px }
}
@media (max-width:700px) {
  .issue-tools { grid-template-columns:minmax(0,1fr) }
  .issue-page select { font-size:14px; padding:4px }
  .issue-page { gap:5px }
  .issue-jump button { min-width:36px }
}
@media (max-width:370px) {
  .issue-jump { gap:2px }
  .issue-jump button { min-width:32px }
  .issue-jump input { width:37px; padding-inline:1px }
  .issue-toggle svg { display:none }
  .issue-page select { font-size:13px }
  .reading { grid-template-columns:repeat(2,minmax(0,1fr)) }
}
</style>
