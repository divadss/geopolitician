<script setup lang="ts">
import { computed, ref } from 'vue'
import type { World } from '../api'
import { copy } from '../folio'
import { defaults, deviceReducedMotion, importance, overviewCurrencies, prefs, themeChoice } from './preferences'
import { t } from './locale'
import Glyph from './AtlasGlyph.vue'

const props = defineProps<{ world:World; clock:boolean }>()
const emit = defineEmits<{ guide:[]; shortcuts:[] }>()
const pauseAt = defineModel<number>('pauseAt', { required:true })
const available = computed(() => new Set(props.world.countries.map(country => country.currency)))
const appearance = () => ({theme:themeChoice.value, density:prefs.density, scale:prefs.scale, contrast:prefs.contrast})
const previous = ref<ReturnType<typeof appearance>>()
const modified = computed(() => themeChoice.value !== 'system' || prefs.density !== defaults.density ||
  prefs.scale !== defaults.scale || prefs.contrast !== defaults.contrast)
function reset() {
  previous.value = appearance()
  const { density, scale, contrast } = defaults
  themeChoice.value = 'system'
  Object.assign(prefs, { density, scale, contrast })
}
function restore() {
  if (!previous.value) return
  const { theme, ...settings } = previous.value
  themeChoice.value = theme
  Object.assign(prefs, settings)
  previous.value = undefined
}
</script>
<template>
  <div class="desk-options">
    <div>
      <section>
        <h3><Glyph name="settings" />Appearance</h3>
        <label>Language<select v-model="prefs.language"><option value="en">English</option><option value="cs">Čeština</option></select></label>
        <label>Theme<select v-model="themeChoice"><option value="system">{{ copy('System','Systém') }}</option><option value="dark">Dark</option><option value="light">Light</option></select></label>
        <label>Layout<select v-model="prefs.density"><option value="comfortable">Comfortable</option><option value="compact">Compact</option></select></label>
        <div class="type-size">
          <label for="reading-scale">{{ copy('Text size','Velikost textu') }} <output for="reading-scale">{{ prefs.scale }} %</output></label>
          <div>
            <button type="button" :disabled="prefs.scale<=95" :aria-label="copy('Smaller text','Zmenšit text')" @click="prefs.scale-=5">A−</button>
            <input id="reading-scale" v-model.number="prefs.scale" type="range" min="95" max="125" step="5" :aria-valuetext="prefs.scale+' %'">
            <button type="button" :disabled="prefs.scale>=125" :aria-label="copy('Larger text','Zvětšit text')" @click="prefs.scale+=5">A+</button>
          </div>
        </div>
        <label>{{ copy('Accessible colours for maps and charts','Barvy map a grafů pro poruchy barvocitu') }}<input v-model="prefs.contrast" aria-label="Accessible map palette" type="checkbox"></label>
        <div class="reset">
          <button v-if="previous && !modified" @click="restore">{{ copy('Undo appearance reset','Vrátit změnu vzhledu') }}</button>
          <button v-else :disabled="!modified" @click="reset">{{ copy('Reset appearance','Obnovit výchozí vzhled') }}</button>
        </div>
      </section>
      <section>
        <h3><Glyph name="dashboard" />{{ t('World overview') }}</h3>
        <label>Overview currency<select v-model="prefs.currency"><option v-for="code of overviewCurrencies" :key="code" :disabled="code!=='USD' && !available.has(code)">{{ code }}</option></select></label>
      </section>
    </div>
    <div>
      <section>
        <h3><Glyph name="atlas" />{{ copy('Map and motion','Mapa a pohyb') }}</h3>
        <label><span>Power saving mode<small>{{ copy('Loads less data in advance and limits map animation.','Méně dat načítá předem a omezí animace mapy.') }}</small></span><input v-model="prefs.saver" type="checkbox" :aria-label="t('Power saving mode')"></label>
        <label>
          <span>Reduce motion<small>{{ deviceReducedMotion ? copy('Motion is reduced in your device settings.','Omezení pohybu je zapnuté v nastavení zařízení.') :
            copy('Stops moving traffic and automatic headline rotation.','Zastaví pohyb dopravy i střídání titulků.') }}</small></span>
          <input type="checkbox" :aria-label="t('Reduce motion')" :checked="deviceReducedMotion || prefs.reduced" :disabled="deviceReducedMotion" @change="prefs.reduced=($event.target as HTMLInputElement).checked">
        </label>
      </section>
      <section>
        <h3><Glyph name="news" />Notifications</h3>
        <label><span>News ticker<small>{{ copy('Headlines in the bottom bar on wide screens.','Titulky ve spodní liště na široké obrazovce.') }}</small></span><input v-model="prefs.ticker" type="checkbox" :aria-label="t('News ticker')"></label>
        <label :class="{inactive:!prefs.ticker}">Prioritize watched countries<input v-model="prefs.alerts" type="checkbox" :disabled="!prefs.ticker"></label>
      </section>
      <section v-if="clock" class="shared-time">
        <h3><Glyph name="timeline" />Shared time</h3>
        <label>Pause on new reports<select v-model="pauseAt"><option :value="5">Off</option><option v-for="(level,i) in importance" :key="level" :value="i">{{ t(level) }} +</option></select></label>
        <small>Applies to the shared clock while this live tab is open.</small>
      </section>
    </div>
    <footer>
      <button @click="emit('guide')"><Glyph name="help" />Quick tour</button>
      <button @click="emit('shortcuts')">{{ copy('Keyboard shortcuts','Klávesové zkratky') }}<kbd v-if="prefs.singleKeys" aria-hidden="true">?</kbd></button>
      <details>
        <summary>Glossary</summary>
        <p>GDP measures output. Annualized GDP multiplies the last monthly figure by twelve. Real growth adjusts for prices.</p>
        <p>Year-on-year change compares the same month one year earlier.</p>
      </details>
    </footer>
  </div>
</template>

<style scoped>
.desk-options {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:18px 34px}
.desk-options h3 {display:flex;align-items:center;gap:8px;margin:0 0 3px;padding-bottom:7px;border-bottom:1px solid var(--line);font-size:19px}
svg {color:var(--mint);flex:none}
section+section {margin-top:18px}
label,.type-size>div,footer,footer button {display:flex;align-items:center;justify-content:space-between;gap:10px}
section>label {min-height:44px;padding:5px 0;cursor:pointer}
section>label:has(input):not(.inactive):hover {color:var(--mint)}
select {width:max(48%,8.6em);max-width:60%;flex-shrink:0;min-width:0;font:inherit;text-overflow:ellipsis}
input {accent-color:var(--mint);cursor:pointer}
input[type=checkbox] {flex:none;margin:0 6px}
small {display:block;max-width:38ch;line-height:1.35;color:var(--muted);margin:2px 0 3px}
.inactive {color:var(--muted);cursor:default}
.inactive input {cursor:default}
.type-size {padding:6px 0}
output {color:var(--mint);font-weight:bold}
.type-size>div {margin-top:4px}
.type-size input {flex:1;min-width:0;height:34px;margin:0}
.type-size button {font:600 16px var(--serif);width:42px}
.type-size button:last-child {font-size:20px}
.reset {display:flex;justify-content:flex-end}
.reset button {font-size:13px;border:0;background:none;color:var(--mint)}
.reset button:enabled:hover {text-decoration:underline}
footer {grid-column:1/-1;border-top:1px solid var(--line);padding-top:12px;align-items:start;gap:14px;flex-wrap:wrap}
footer details {flex:1 1 190px}
summary {display:list-item;min-height:36px;padding:7px 0}
@media (max-width:760px) {
  .desk-options {grid-template-columns:minmax(0,1fr)}
  section>label {min-height:49px}
  select {min-height:40px}
  footer details {flex-basis:auto}
  footer details[open] {flex-basis:100%}
}
@media (max-width:440px) {
  .shared-time label {display:grid;grid-template-columns:minmax(0,1fr);gap:4px;padding-top:10px}
  .shared-time select {width:100%;max-width:none}
  select {font-size:16px}
}
</style>
