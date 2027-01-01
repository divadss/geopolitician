<script setup lang="ts">
import { onMounted, onUnmounted, ref } from 'vue'
import { copy } from './folio'

defineProps<{ label:string }>()
const viewport = ref<HTMLDivElement>()
const table = ref<HTMLTableElement>()
const left = ref(false)
const right = ref(false)
let resize: ResizeObserver | undefined

function measure() {
  const box=viewport.value
  if (!box) return
  left.value=box.scrollLeft>1
  right.value=box.scrollLeft+box.clientWidth<box.scrollWidth-1
}
onMounted(()=>{
  resize = new ResizeObserver(measure)
  resize.observe(viewport.value!)
  resize.observe(table.value!)
  measure()
})
onUnmounted(()=>resize?.disconnect())

// Keep the month in view and line the next value up with its left edge.
function move(direction:1|-1) {
  const box=viewport.value!
  const cells=table.value?.tHead?.rows[0]?.cells
  if (!cells?.length) return
  const limit=box.scrollWidth-box.clientWidth
  const frozen=cells[0]!.offsetWidth
  const stops=Array.from(cells, cell=>Math.max(0,cell.offsetLeft-frozen))
  const next=direction>0 ? stops.find(x=>x>box.scrollLeft+1) ?? limit
    : stops.reverse().find(x=>x<box.scrollLeft-1) ?? 0
  box.scrollLeft=Math.min(limit,next)
  measure()

  // A control can fit at the bottom of the sheet while its table is still
  // off-screen. Reveal the first value, but leave later months in place
  // when the reader has already scrolled down a long ledger.
  const sheet=box.closest('.territory-body')
  const row=table.value?.tBodies[0]?.rows[0] ?? cells[0]!
  if (sheet) {
    const bottom=Math.min(sheet.getBoundingClientRect().bottom,document.documentElement.clientHeight)
    const clipped=row.getBoundingClientRect().bottom-bottom
    if (clipped>0) sheet.scrollBy({top:Math.ceil(clipped)+8,behavior:'instant'})
  }
}
</script>

<template>
  <div class="ledger-reader">
    <div v-if="left || right" class="ledger-controls">
      <button type="button" :disabled="!left" :aria-label="copy('Previous column','Předchozí sloupec')" @click="move(-1)">‹</button>
      <span>{{ copy('Scroll columns','Posun sloupců') }}</span>
      <button type="button" :disabled="!right" :aria-label="copy('Next column','Další sloupec')" @click="move(1)">›</button>
    </div>
    <div
      ref="viewport" class="ledger-viewport" :role="left || right ? 'region' : undefined"
      :tabindex="left || right ? 0 : undefined" :aria-label="left || right ? label : undefined"
      @scroll.passive="measure" @keydown.left.self.prevent="move(-1)" @keydown.right.self.prevent="move(1)"
    >
      <table ref="table" :aria-label="label"><slot /></table>
    </div>
  </div>
</template>

<style scoped>
.ledger-reader {max-width:100%;min-width:0;container:monthly-ledger / inline-size;--month-width:76px}
.ledger-controls {display:flex;align-items:center;justify-content:space-between;gap:6px;margin-block:6px;color:var(--muted);font-size:13px}
.ledger-controls button {width:42px;min-height:40px;padding:0;font-size:21px}
.ledger-viewport {position:relative;max-width:100%;overflow-x:auto;overscroll-behavior-x:contain}
.ledger-viewport:focus-visible {outline:2px solid var(--mint);outline-offset:2px}
.ledger-viewport table {width:100%;min-width:470px;margin:0;font-variant-numeric:tabular-nums}
.ledger-viewport :deep(tr > :first-child) {
  position:sticky;left:0;white-space:nowrap;z-index:1;background:var(--raised);
  box-shadow:1px 0 var(--line);width:1%;text-align:left
}
.ledger-viewport :deep(:is(td,th)) {overflow-wrap:anywhere}
/* Both ledgers have a month followed by four measures. A small screen
   shows the month and two complete measures at each end of the scroll. */
@container monthly-ledger (max-width:469px) {
  .ledger-viewport {scroll-snap-type:x proximity;scroll-padding-inline-start:var(--month-width)}
  .ledger-viewport table {table-layout:fixed;width:calc(200% - var(--month-width));min-width:0;max-width:none}
  .ledger-viewport :deep(tr > :first-child) {width:var(--month-width)}
  .ledger-viewport :deep(thead th:not(:first-child)) {scroll-snap-align:start}
}
@container monthly-ledger (max-width:228px) {
  .ledger-viewport table {width:calc(400% - 3 * var(--month-width))}
}
</style>
