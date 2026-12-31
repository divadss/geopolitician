<script setup lang="ts">
import { computed, nextTick, ref, watch } from 'vue'
import { copy } from '../folio'
import { flagAsset } from '../map-assets'
import { formatValue, type RankedCountry, type RankingTarget } from '../rankings'
import { t } from './locale'
import { compact, countrySearchKey, displayCountry, fold, prefs, star } from './preferences'
import Spark from './AtlasSpark.vue'
import Glyph from './AtlasGlyph.vue'

const props = defineProps<{ rows: RankedCountry[] }>()
const emit = defineEmits<{ inspect: [id:string]; events: []; ranks: [target:RankingTarget] }>()
const search = ref<HTMLInputElement>()
const query = ref('')
const cursor = ref(0)
const removed = ref<{ name:string; ids:string[] }>()
const chosen = ref<string[]>([])
const sorted = computed(() => {
  const byName = new Intl.Collator(prefs.language)
  return props.rows.map(row => ({ row, name:displayCountry(row), key:countrySearchKey(row) }))
    .sort((a,b) => byName.compare(a.name,b.name))
})
function followed(row:RankedCountry) {
  return [row.id,...(row.members ?? [])].filter(id => prefs.stars.includes(id))
}
const watched = computed(() => sorted.value.filter(({row}) => followed(row).length))
const picking = computed(() => watched.value.length > 5)
const compareIds = computed(() => watched.value.map(({row}) => row.id)
  .filter(id => !picking.value || chosen.value.includes(id)))
watch(watched, list => { chosen.value = chosen.value.filter(id => list.some(({row}) => row.id === id)) })
const words = computed(() => fold(query.value).split(/\s+/).filter(Boolean))
const matches = computed(() => {
  if (!words.value.length) return []
  const exact = fold(query.value)
  return sorted.value.filter(item => words.value.every(word => item.key.includes(word)))
    .map(item => ({ ...item, active:!!followed(item.row).length,
      exact:item.row.id.toLowerCase() === exact || fold(item.name) === exact }))
    .sort((a,b) => Number(b.exact)-Number(a.exact)).slice(0,8)
})
watch(matches, () => { cursor.value = 0 })
function move(by:number) {
  cursor.value = Math.max(0, Math.min(matches.value.length - 1, cursor.value + by))
  void nextTick(() => document.getElementById('watch-option-'+cursor.value)?.scrollIntoView({block:'nearest'}))
}
function add(index:number) {
  const item = matches.value[index]
  if (!item || item.active) return
  star(item.row.id)
  removed.value = undefined
  query.value = ''
  search.value?.focus()
}
function remove(row:RankedCountry) {
  // One federation row can represent several countries followed before union.
  const ids = followed(row)
  removed.value = {name:displayCountry(row), ids}
  prefs.stars = prefs.stars.filter(id => !ids.includes(id))
  void nextTick(() => undoButton.value?.focus())
}
const undoButton = ref<HTMLButtonElement>()
function undo() {
  if (!removed.value) return
  prefs.stars = Array.from(new Set([...prefs.stars, ...removed.value.ids]))
  removed.value = undefined
  search.value?.focus()
}
function clear(event:KeyboardEvent) {
  if (!query.value) return
  event.preventDefault()
  event.stopPropagation()
  query.value = ''
}
</script>

<template>
  <div class="watchlist">
    <div class="watch-pick">
      <Glyph name="search" />
      <input
        ref="search" v-model="query" type="search" role="combobox" autocomplete="off" spellcheck="false"
        :aria-label="copy('Follow a country','Přidat sledovanou zemi')"
        :placeholder="copy('Country or code…','Název nebo kód státu…')"
        aria-autocomplete="list" aria-controls="watch-results" :aria-expanded="!!matches.length"
        :aria-activedescendant="matches.length ? 'watch-option-'+cursor : undefined"
        @keydown.down.prevent="move(1)" @keydown.up.prevent="move(-1)" @keydown.enter.prevent="add(cursor)" @keydown.esc="clear"
      >
    </div>
    <div v-show="matches.length" id="watch-results" role="listbox" :aria-label="copy('Countries','Země')">
      <button
        v-for="({row,name,active},index) in matches" :id="'watch-option-'+index" :key="row.id" type="button" role="option"
        tabindex="-1" :aria-selected="cursor===index" :disabled="active" @click="add(index)"
      >
        <svg viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(row.flag)" width="100%" height="100%" /></svg>
        <span>{{ name }}</span>
        <span>{{ active ? copy('Following','Sledujete') : copy('+ Follow','+ Sledovat') }}</span>
      </button>
    </div>
    <p v-if="words.length && !matches.length" role="status" class="note">{{ copy('No matches. Try a shorter name or the country code.','Nic nenalezeno. Zkuste kratší název nebo kód státu.') }}</p>
    <div v-if="removed" class="watch-notice" role="status">
      <span>{{ copy('Removed','Odebráno') }} · {{ removed.name }}</span>
      <button ref="undoButton" type="button" @click="undo">{{ copy('Undo','Vrátit') }}</button>
    </div>
    <p v-if="!watched.length && !words.length" class="note">
      {{ copy('Add a country above or use the star next to its name on the map. This list is saved on this device.',
              'Vyhledejte stát nahoře nebo ho označte hvězdičkou v detailu na mapě. Seznam se ukládá na tomto zařízení.') }}
    </p>
    <template v-if="watched.length">
      <div class="watch-actions">
        <button type="button" :aria-label="t('Watchlist reports')" @click="emit('events')"><Glyph name="news" />{{ t('Events') }}</button>
        <button v-if="watched.length>1" type="button" :disabled="compareIds.length<2" @click="emit('ranks',{compare:compareIds})">
          <Glyph name="rankings" />{{ t('Compare') }} · {{ compareIds.length }}
        </button>
      </div>
      <p v-if="picking" class="note">Select 2–5 countries to compare.</p>
      <div v-for="{row,name} in watched" :key="row.id" class="watch-item">
        <input
          v-if="picking" v-model="chosen" type="checkbox" :value="row.id" :aria-label="t('Compare')+' '+name"
          :disabled="chosen.length>=5 && !chosen.includes(row.id)"
        >
        <button type="button" class="watch-country" @click="emit('inspect',row.chair ?? row.id)">
          <svg class="watch-flag" viewBox="0 0 640 480" aria-hidden="true"><use :href="flagAsset(row.flag)" width="100%" height="100%" /></svg>
          <strong>{{ name }}</strong>
          <Spark :label="name" :values="row.history.map(h=>h.realOutputUsd)" />
          <small v-if="row.growth!=null">{{ t('Real GDP growth') }} · {{ formatValue(row,'growth') }}</small>
          <small v-else-if="row.population!=null">{{ t('Population') }} · {{ compact(row.population) }}</small>
        </button>
        <button class="watch-remove" type="button" :aria-label="t('Unfollow')+' '+name" :title="t('Unfollow')+' '+name" @click="remove(row)">★</button>
      </div>
    </template>
    <span class="watch-announcement" role="status">{{ t('Watchlist') }} · {{ watched.length }}</span>
  </div>
</template>

<style scoped>
.watchlist { container:watchlist / inline-size }
.watch-announcement { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%) }
.watch-pick { position:relative; display:flex; align-items:center }
.watch-pick svg { position:absolute; left:11px; color:var(--muted); pointer-events:none }
.watch-pick input {
  width:100%; min-width:0; border:1px solid var(--line); background:var(--raised); color:var(--text); font-size:max(16px,var(--copy));
  min-height:44px; padding:8px 8px 8px 40px
}
.watch-pick input::placeholder { color:var(--muted); text-overflow:ellipsis }
#watch-results { max-height:min(265px,36dvh); overflow:auto; border:1px solid var(--line); border-top:0; overscroll-behavior:contain }
#watch-results button, .watch-actions button, .watch-notice { display:flex; align-items:center; gap:9px; text-align:left }
#watch-results button { width:100%; min-height:42px; border:0; border-radius:0; background:none }
#watch-results svg, .watch-flag { width:26px; flex:none }
#watch-results button[aria-selected=true], #watch-results button:hover { background:var(--hover); box-shadow:inset 3px 0 var(--mint) }
#watch-results button span:last-child { color:var(--mint); margin-left:auto; flex:none }
.watch-notice { justify-content:space-between; color:var(--muted); padding-block:8px }
.watch-actions { display:flex; flex-wrap:wrap; align-items:center; gap:8px; margin-block:14px; justify-content:space-between }
.watch-actions button { min-height:40px; font-size:var(--copy) }
.watch-actions svg { width:17px }
.watch-item { display:flex; align-items:center; gap:6px; border-top:1px solid var(--line) }
.watch-item input { flex:none }
.watch-item button { background:none; border:none; min-height:42px }
.watch-item button:hover { background:var(--hover) }
.watch-country { flex:1; min-width:0; display:grid; align-items:center; grid-template-columns:26px minmax(0,1.2fr) minmax(0,1fr) minmax(0,1.4fr); gap:8px; text-align:left; padding:10px 6px }
.watch-country .spark { width:100%; height:24px; color:var(--mint) }
.watch-country small { grid-column:-2; text-align:right; color:var(--muted) }
.watch-remove { flex:none; width:42px; font-size:21px; color:var(--mint) }
@container watchlist (max-width:540px) {
  .watch-country { grid-template-columns:26px minmax(0,1fr); gap:4px 8px }
  .watch-country small { text-align:left }
  .watch-country .spark { display:none }
  .watch-pick input::placeholder { font-size:14px }
  .watch-actions { gap:4px }
  .watch-actions button { min-height:42px; font-size:14px; padding-inline:7px; gap:5px }
  .watch-actions svg { width:16px }
}
</style>
