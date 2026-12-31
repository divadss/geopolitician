<script setup lang="ts">
import { computed, provide, reactive, ref, watch } from 'vue'
import { layerFilterKey } from './map-settings'
import { copy } from './folio'
import { fold } from './observer/preferences'
import Glyph from './observer/AtlasGlyph.vue'

const emit = defineEmits<{ close: [] }>()
const panel = ref<HTMLElement>()
const input = ref<HTMLInputElement>()
const query = ref('')
const enabledOnly = ref(false)
const words = computed(() => fold(query.value).split(/\s+/).filter(Boolean))
const filtering = computed(() => words.value.length > 0 || enabledOnly.value)
const enabled = reactive(new Set<symbol>())
const matching = reactive(new Set<symbol>())
provide(layerFilterKey, {
  words, enabledOnly, enabled, matching,
  focusSearch: () => input.value?.focus({ preventScroll:true }),
})

watch([query, enabledOnly], () => panel.value?.scrollTo(0,0))
function reset() {
  query.value = ''
  enabledOnly.value = false
  input.value?.focus({ preventScroll:true })
}
function escape(event: KeyboardEvent) {
  event.preventDefault()
  event.stopPropagation()
  if (filtering.value) reset()
  else emit('close')
}
function firstResult() {
  panel.value?.querySelector<HTMLInputElement>('.layer-row input:enabled')?.focus()
}
function goToSaved() {
  const heading = panel.value?.querySelector<HTMLElement>('.saved-views-title')
  heading?.focus({ preventScroll:true })
  heading?.scrollIntoView({ block:'start' })
}
</script>

<template>
  <div
    ref="panel" class="map-layer-options" :class="{ filtering }" role="region"
    aria-label="Map layers" @keydown.esc="escape"
  >
    <div class="layer-search">
      <div>
        <Glyph name="search" />
        <input
          ref="input" v-model="query" type="search" :aria-label="copy('Find a layer','Najít vrstvu')"
          :placeholder="copy('Find a layer…','Najít vrstvu…')" autocomplete="off" spellcheck="false"
          @keydown.down.prevent="firstResult" @keydown.enter.prevent="firstResult"
        >
      </div>
      <button
        type="button" class="layer-enabled" :aria-pressed="enabledOnly" :title="copy('Only show enabled layers','Ukázat jen zapnuté vrstvy')"
        @click="enabledOnly = !enabledOnly"
      >{{ copy('Enabled','Zapnuté') }} <b>{{ enabled.size }}</b></button>
      <button type="button" class="layer-close" :aria-label="copy('Close layers','Zavřít vrstvy')" @click="emit('close')">×</button>
    </div>
    <div v-if="filtering" class="layer-matches">
      <span role="status">{{ copy('Matches','Nalezeno') }} · {{ matching.size }}</span>
      <button type="button" class="text-button" @click="reset">{{ copy('Show all','Zobrazit vše') }}</button>
    </div>
    <p v-if="filtering && !matching.size" class="layers-empty">
      {{ copy('No layers match this filter. Try a shorter name or show all layers.', 'Tomuto filtru neodpovídá žádná vrstva. Zkuste kratší název nebo zobrazte vše.') }}
    </p>
    <div class="layer-columns">
      <div class="layer-column">
        <template v-if="!filtering">
          <div class="layer-views-heading">
            <h3 class="layer-title">{{ copy('Map views','Pohledy na mapu') }}</h3>
            <button type="button" class="text-button jump-views" @click="goToSaved">
              {{ copy('Saved views','Uložené pohledy') }} ↓
            </button>
          </div>
          <slot name="views" />
        </template>
        <section class="geographic-layers">
          <h3 class="layer-title">Geography</h3>
          <slot name="geography" />
        </section>
        <section class="civil-layers">
          <h3 class="layer-title">Civil infrastructure</h3>
          <slot name="civil" />
        </section>
      </div>
      <div class="layer-column">
        <slot v-if="!filtering" name="overlays" />
        <section class="security-layers">
          <h3 class="layer-title">Security and society</h3>
          <slot v-if="!filtering" name="perspective" />
          <slot name="security" />
        </section>
        <slot v-if="!filtering" name="saved" />
      </div>
    </div>
    <slot v-if="!filtering" name="footer" />
  </div>
</template>

<style>
.shell .map-layers .map-layer-options {
  padding:0; scroll-padding:68px 0 10px; scrollbar-width:thin; color:var(--text); overflow-wrap:anywhere;
  container:layers / inline-size;
}
.layer-search {
  position:sticky; top:0; z-index:1; display:flex; align-items:center; gap:7px;
  padding:10px 12px; background:var(--panel); border-bottom:1px solid var(--line)
}
.layer-search > div { position:relative; flex:1; min-width:0; display:flex; align-items:center }
.layer-search svg { width:17px; position:absolute; left:10px; pointer-events:none; color:var(--muted) }
:root .map-layer-options :is(input[type=search],.saved-views input) {
  border:1px solid var(--line); background:var(--raised); padding:7px 8px; width:100%; min-width:0;
  min-height:38px; font-size:max(16px,var(--copy)); color:var(--text)
}
:root .map-layer-options input[type=search] { padding-left:34px }
.map-layer-options input::placeholder { color:var(--muted); opacity:1 }
:root .map-layer-options .layer-search button { min-height:38px; flex:none; height:auto }
:root .map-layer-options .layer-enabled { display:flex; gap:7px; align-items:center; padding:6px 9px; font-size:var(--copy); border-color:var(--line) }
:root .map-layer-options .layer-enabled[aria-pressed=true] { border-color:var(--mint); background:var(--hover); color:var(--mint); box-shadow:inset 0 -2px var(--mint) }
.layer-enabled b { font-weight:700; font-variant-numeric:tabular-nums }
:root .map-layer-options .layer-close {
  padding:0; width:38px; border:0; background:none; font-size:22px; color:var(--text)
}
:root .map-layer-options .layer-close:hover { background:var(--hover) }
.layer-matches { display:flex; align-items:center; justify-content:space-between; gap:8px; color:var(--muted); font-size:var(--copy); margin:4px 12px }
.layers-empty { margin:8px 14px 18px; font-size:var(--copy); line-height:1.55 }
.layer-columns { padding:0 12px; margin-bottom:12px; min-width:0 }
.layer-column { min-width:0 }
.layer-column > section:not(:has(.layer-row,.layer-picker)), .filtering .layer-column:not(:has(.layer-row)),
.filtering .layer-column section:not(:has(.layer-row)), .filtering .security-layers > :is(select,.map-layer-hint) { display:none }
.layer-column .layer-title { display:flex; align-items:center; gap:12px; margin:0; padding:6px 0; border-top:none }
.layer-views-heading { display:flex; flex-wrap:wrap; align-items:baseline; gap:0 6px; justify-content:space-between; margin-block:5px }
.layer-views-heading .layer-title { flex:auto }
:root .layer-views-heading .jump-views { font-size:var(--caption); background:none; border:none; color:var(--mint); padding:4px; min-height:32px }
:root .layer-views-heading .jump-views:hover { background:var(--hover); text-decoration:underline }
.layer-title::after { content:''; flex:1; height:1px; background:var(--line) }
.layer-column .saved-maps { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:5px; margin:0 0 6px }
:root .layer-column .saved-maps button { display:flex; align-items:center; justify-content:start; text-align:left; font-size:var(--copy); min-height:36px; line-height:1.25 }
.layer-column .saved-maps button:has(.map-preview) { padding:5px 8px }
.map-layer-options .map-preview { flex:none; margin-right:6px }
:root .layer-column .saved-maps button[aria-pressed=true] { border-color:var(--mint); color:var(--mint); box-shadow:inset 3px 0 var(--mint) }
:root .layer-column .saved-maps button:hover { background:var(--hover) }
.layer-shortcut { grid-column:1/-1; color:var(--muted); font-size:var(--caption); padding-block:4px }
.layer-column .layer-picker { padding:3px 0; justify-content:space-between }
.layer-column .layer-picker select, .layer-column .country-field { min-width:0; flex:0 1 62% }
.layer-column .country-field select { flex:1 }
:root .map-layer-options .layer-column select { min-height:36px; max-width:100%; font-size:var(--copy); text-overflow:ellipsis }
.layer-column .overlay-presets { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); padding:8px }
.overlay-presets legend { font-weight:600; color:var(--muted); padding-inline:5px }
.layer-column .overlay-presets button { font-size:var(--copy); white-space:normal; min-height:36px }
.layer-column .layer-row { border-bottom:1px solid var(--ruling) }
.layer-column .layer-row > label { cursor:pointer; padding:7px 4px; min-height:36px; font-size:var(--copy); color:var(--text); line-height:1.32 }
.layer-row > label > input[type=checkbox] { width:17px; height:17px }
.layer-row > label:has(input:checked) { font-weight:600 }
.layer-row > label:has(input:disabled) { cursor:progress; color:var(--muted) }
.layer-row .map-layer-hint { margin:0 4px 8px 29px; font-size:var(--caption); color:var(--muted); text-wrap:pretty }
.layer-row .infrastructure-picker { margin:0 0 8px }
.layer-group { margin-top:10px }
.layer-group label { font-weight:bold }
.layer-group ~ .layer-row:has(.site-key) label { padding-left:18px }
.layer-column .saved-views { grid-template-columns:minmax(0,1fr) auto; gap:6px }
.layer-column .saved-views :is(span,.view-feedback) { min-width:0; grid-column:1/-1; display:flex; gap:4px }
.layer-column .saved-views span button:first-child { flex:1; min-width:0; white-space:normal }
:root .layer-column .saved-views span button:last-child { padding:0; width:38px; font-size:19px; justify-content:center }
.view-feedback { justify-content:space-between; align-items:center; color:var(--muted); font-size:var(--copy); line-height:1.35 }
:root .layer-column .layer-toolbar-toggle { width:100%; padding:7px 0; text-align:left; background:none; border:none; color:var(--mint) }
.map-layer-options .layer-footer { margin:4px 12px; padding:10px 0; font-size:var(--caption) }
@container layers (min-width:590px) {
  .layer-columns { display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:14px }
  .layer-column + .layer-column { border-left:1px solid var(--line); padding-left:14px }
  .filtering .layer-column:has(.layer-row):not(:has(+ .layer-column .layer-row)):first-child,
  .filtering .layer-column:not(:has(.layer-row)) + .layer-column { grid-column:1/-1; border:none; padding-left:0 }
  .layer-footer { display:flex; align-items:center; justify-content:space-between; gap:12px }
  .layer-footer button { flex:none }
}
@container layers (max-width:380px) {
  .layer-matches { font-size:var(--caption) }
  .layer-search { padding:7px 6px 7px 10px; gap:4px }
  :root .map-layer-options .layer-enabled { padding:5px 6px; font-size:calc(13px * var(--reading-scale)); gap:4px }
  .layer-search input::placeholder { font-size:14px }
  .layer-columns { padding-inline:10px }
}
@media (pointer:coarse), (max-width:790px) {
  .layer-shortcut { display:none }
  :root .map-layer-options .layer-column :is(label,button,select), :root .map-layer-options .layer-search :is(input,button) { min-height:42px }
}
</style>
