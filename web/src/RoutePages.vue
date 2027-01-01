<script lang="ts">
export const routePageSize = 12
</script>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { copy } from './folio'
import { numberFormat } from './format'

const props = defineProps<{
  count:number; total:number; active:boolean; summary?:string; kind?:'terminals'|'countries'|'stations'|'postings'|'fleets'
}>()
const emit = defineEmits<{ reset:[] }>()
const page = defineModel<number>({ required:true })
const number = numberFormat({ maximumFractionDigits:0 })
const pageSize = routePageSize
const labels = computed(() => {
  if (props.kind === 'fleets') return {
    items:copy('Fleets','Flotily'), back:copy('Previous fleets','Předchozí flotily'),
    page:copy('Page of fleets','Strana s flotilami'), next:copy('Next fleets','Další flotily'),
  }
  if (props.kind === 'stations') return {
    items:copy('Bases','Základny'), back:copy('Previous bases','Předchozí základny'),
    page:copy('Page of bases','Strana se základnami'), next:copy('Next bases','Další základny'),
  }
  if (props.kind === 'postings') return {
    items:copy('Records','Záznamy'), back:copy('Previous postings','Předchozí umístění'),
    page:copy('Page of postings','Strana s přesuny'), next:copy('Next postings','Další umístění'),
  }
  if (props.kind === 'countries') return {
    items:copy('Countries','Státy'), back:copy('Previous countries','Předchozí státy'),
    page:copy('Page of countries','Strana se státy'), next:copy('Next countries','Další státy'),
  }
  if (props.kind === 'terminals') return {
    items:copy('Terminals','Terminály'), back:copy('Previous terminals','Předchozí terminály'),
    page:copy('Page of terminals','Strana s terminály'), next:copy('Next terminals','Další terminály'),
  }
  return {
    items:copy('Routes','Trasy'), back:copy('Previous routes','Předchozí trasy'),
    page:copy('Page of routes','Strana s trasami'), next:copy('Next routes','Další trasy'),
  }
})
const list = ref<HTMLElement>()
const pages = computed(() => Math.ceil(props.count / pageSize))
const start = computed(() => (page.value - 1) * pageSize)
watch(pages, n => { page.value = Math.max(1, Math.min(n, page.value)) }, { immediate:true })
function jump(event:Event) {
  const field = event.target as HTMLInputElement
  const next = Number.isInteger(field.valueAsNumber) ? Math.max(1, Math.min(field.valueAsNumber, pages.value)) : page.value
  field.value = String(next)
  page.value = next
}
function turn(delta:number) {
  page.value += delta
  list.value?.scrollIntoView({ block:'start' })
  list.value?.focus({ preventScroll:true })
}
</script>

<template>
  <div ref="list" class="route-toolbar" tabindex="-1">
    <div role="status">
      <b>{{ labels.items }} · {{ number.format(count) }}<template v-if="count !== total"> / {{ number.format(total) }}</template></b>
      <small v-if="count && summary">{{ summary }}</small>
      <span v-if="pages>1" class="sr-only">{{ copy('Page','Strana') }} {{ page }} / {{ pages }}</span>
    </div>
    <button v-if="active" type="button" class="text-button" @click="emit('reset')">{{ copy('Reset filters','Výchozí filtry') }}</button>
    <div v-if="pages>1" class="route-pages">
      <button type="button" :disabled="page===1" :aria-label="labels.back" @click="page--">‹</button>
      <input
        type="number" inputmode="numeric" min="1" :max="pages" :value="page"
        :aria-label="labels.page" @focus="($event.target as HTMLInputElement).select()"
        @change="jump" @keydown.enter.prevent="($event.target as HTMLInputElement).blur()"
      >
      <span>/ {{ pages }}</span>
      <button type="button" :disabled="page===pages" :aria-label="labels.next" @click="page++">›</button>
    </div>
  </div>
  <slot :start="start" :end="start+pageSize" />
  <div v-if="pages>1" class="route-footer">
    <button type="button" :disabled="page===1" @click="turn(-1)">Previous</button>
    <span>{{ page }} / {{ pages }}</span>
    <button type="button" :disabled="page===pages" @click="turn(1)">Next</button>
  </div>
</template>

<style>
.route-reader { font-variant-numeric:tabular-nums; container-type:inline-size }
.route-filters { display:grid; grid-template-columns:repeat(3,minmax(0,1fr)); gap:5px; margin:8px 0 }
.route-filters input[type=search] { grid-column:1/-1 }
.route-filters:has(select:nth-child(3):last-child) { grid-template-columns:repeat(2,minmax(0,1fr)) }
.route-filters :is(input[type=search],select),.route-pages input {
  width:100%; min-width:0; border:1px solid var(--line); padding:6px; background:var(--raised);
  color:var(--text); font:inherit; font-size:14px; min-height:36px; text-overflow:ellipsis
}
.route-toolbar,.route-pages,.route-footer { display:flex; align-items:center; gap:5px }
.route-toolbar { flex-wrap:wrap; margin-block:8px; scroll-margin-block-start:5px }
.route-toolbar:focus { outline-offset:2px }
.route-toolbar [role=status] { font-size:14px; line-height:1.35; margin-inline-end:auto }
.route-toolbar small { display:block; font-size:13px; color:var(--muted) }
.route-pages { margin-left:auto; font-size:13px; color:var(--muted) }
.route-pages button { font-size:20px; padding:2px 6px; min-height:36px; min-width:36px }
.route-pages input { width:46px; appearance:textfield; padding-inline:1px; text-align:center }
.route-pages input::-webkit-inner-spin-button { appearance:none }
.route-toolbar .text-button { color:var(--blue-ink); padding:5px; min-height:34px }
.route-footer { justify-content:space-between; margin-block:10px; font-size:14px }
.route-footer button { min-height:40px }
.route-reader .sr-only { position:absolute; width:1px; height:1px; overflow:hidden; clip-path:inset(50%); white-space:nowrap }
@container (max-width:530px) {
  .route-filters { grid-template-columns:repeat(2,minmax(0,1fr)) }
  .route-filters select:last-child:not(:nth-child(3)) { grid-column:1/-1 }
}
@container (max-width:460px) {
  .route-pages { gap:3px }
  .route-reader .route-toolbar [role=status] { flex:1 1 124px }
}
@container (max-width:350px) {
  .route-toolbar .route-pages { flex:1 1 100%; justify-content:center }
  .route-filters select { grid-column:1/-1 }
}
@media (pointer:coarse) {
  .route-filters :is(input[type=search],select),.route-pages :is(button,input),.route-toolbar .text-button { min-height:42px }
  .route-pages button { min-width:42px }
  .route-filters input[type=search],.route-pages input { font-size:16px }
}
</style>
