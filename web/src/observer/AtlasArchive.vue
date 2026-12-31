<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { AtlasCountry, World } from '../api'
import { dateFormat } from '../format'
import { copy } from '../folio'
import { localRegion } from './place-names'
import { displayCountry } from './preferences'
import Glyph from './AtlasGlyph.vue'

const props = defineProps<{ world:World; atlas:AtlasCountry[]; dates:string[]; snapshot:string; chronicle:boolean }>()
const emit = defineEmits<{ jump:[on:string]; journal:[] }>()
const calendar = dateFormat({ dateStyle:'long', timeZone:'UTC' })
const label = (on:string) => calendar.format(new Date(on+'T00:00:00Z'))
const dates = computed(() => [...props.dates].sort())
// New snapshots can arrive while a reader is choosing a date. Keep the date, not its position.
const selected = ref(props.snapshot)
watch(dates, list => {
  if (!list.includes(selected.value)) selected.value = list.at(-1) ?? ''
}, { immediate:true })
const position = computed({
  get:() => dates.value.indexOf(selected.value),
  set:(index:number) => { selected.value = dates.value[index] ?? selected.value },
})
const milestones = computed(() => {
  const transfers = (props.world.administration ?? [])
    .filter(a => a.sovereign && a.sovereign !== a.recognizedTerritory)
  const regions = new Map(transfers.length ? props.atlas.flatMap(c=>c.regions.map(r=>[r.id,r] as const)) : [])
  const names = new Map(props.atlas.map(c => [c.id,displayCountry(c)]))
  const changes = transfers.map(a => {
    const region = regions.get(a.regionId)
    return {
      id:'transfer-'+a.regionId, since:a.effectiveOn,
      name:(region ? localRegion(region) : a.regionId)+' · '+(names.get(a.recognizedTerritory) ?? a.recognizedTerritory)+
        ' → '+(names.get(a.sovereign!) ?? a.sovereign),
    }
  })
  return [...props.world.constitution?.states ?? [],...props.world.constitution?.federations ?? [],...changes]
    .sort((a,b) => b.since.localeCompare(a.since))
    .map(item => {
      const after = dates.value.findIndex(d => d>=item.since)
      return { id:item.id, name:displayCountry(item), since:item.since,
        before:after<0 ? dates.value.at(-1) : dates.value[after-1], after:dates.value[after] }
    })
})
</script>
<template>
  <div class="archive">
    <p>Archived dates show the world as it was. The shared clock keeps its current setting.</p>
    <div v-if="selected" class="time-strip">
      <div v-if="dates.length>1" class="choose">
        <button :disabled="!position" :aria-label="copy('Previous snapshot','Předchozí snímek')" @click="position--"><Glyph name="last" /></button>
        <select v-model="selected" :aria-label="copy('Snapshot date','Datum snímku')">
          <option v-for="on of dates" :key="on" :value="on">{{ label(on) }}</option>
        </select>
        <button :disabled="position>=dates.length-1" :aria-label="copy('Next snapshot','Další snímek')" @click="position++"><Glyph name="last" /></button>
        <input v-model.number="position" type="range" min="0" :max="dates.length-1" aria-label="Snapshot position" :aria-valuetext="label(selected)">
        <div class="ends"><span>{{ label(dates[0]!) }}</span><span>{{ label(dates.at(-1)!) }}</span></div>
      </div>
      <strong v-else>{{ label(selected) }}</strong>
      <div class="actions">
        <button class="primary" @click="emit('jump',selected)">View snapshot</button>
        <button v-if="snapshot" @click="emit('jump','')">Back to live</button>
      </div>
    </div>
    <p v-else class="empty">{{ copy('There are no saved dates for this world yet.','Pro tento svět zatím nejsou uložené žádné snímky.') }}</p>
    <div v-if="chronicle || (snapshot && !selected)" class="links">
      <button v-if="snapshot && !selected" @click="emit('jump','')">Back to live</button>
      <button v-if="chronicle" @click="emit('journal')"><Glyph name="journal" />Open chronicle</button>
    </div>
    <h3 v-if="milestones.length">Changes of sovereignty</h3>
    <article v-for="m of milestones" :key="m.id">
      <div><small>{{ label(m.since) }}</small><b>{{ m.name }}</b></div>
      <div class="actions">
        <button v-if="m.before" :title="label(m.before)" @click="emit('jump',m.before)">Before</button>
        <button v-if="m.after" :title="label(m.after)" @click="emit('jump',m.after)">After</button>
        <button v-else-if="snapshot" @click="emit('jump','')">Back to live</button>
      </div>
    </article>
  </div>
</template>

<style scoped>
.archive p {margin:0 0 15px}
.time-strip,.empty {padding:16px;border:1px solid var(--line);border-radius:var(--round);background:var(--raised)}
.time-strip {display:grid;gap:14px;text-align:center}
.time-strip strong,.choose select {font:600 1.4em var(--serif)}
.choose {display:grid;grid-template-columns:42px minmax(0,1fr) 42px;gap:0 10px;align-items:center}
.choose button,.links button {display:flex;align-items:center;gap:8px;justify-content:center}
.choose button:last-of-type svg {transform:rotate(180deg)}
.choose select {max-width:none;width:100%;text-align:center;text-overflow:ellipsis}
.choose input {grid-column:1/-1;width:100%;height:34px;margin:6px 0 0;accent-color:var(--mint);cursor:pointer}
.choose .ends,article,.actions,.links {display:flex;align-items:center;gap:8px;flex-wrap:wrap}
.ends {grid-column:1/-1;font-size:.86em;color:var(--muted)}
.ends,article {justify-content:space-between}
article {border-top:1px solid var(--line);padding-block:10px}
article small {display:block;color:var(--muted)}
.actions,.links {justify-content:center}
.links {margin-top:12px}
.links button {background:transparent;color:var(--mint);border-color:transparent}
.links button:hover {text-decoration:underline}
.links svg {flex:none}
@media (max-width:560px) {
  .time-strip {padding:12px 8px}
  .choose {gap:0 4px;grid-template-columns:38px minmax(0,1fr) 38px}
  .choose select {font-size:16px;padding:4px 0}
  .ends {font-size:12px}
  .time-strip .actions button {flex:1 1 152px}
}
@media (max-width:410px) {
  .choose select {grid-column:1/-1;grid-row:1;font-size:18px}
  .choose input {grid-column:2;grid-row:2;margin:0}
  .choose {row-gap:6px}
}
</style>
