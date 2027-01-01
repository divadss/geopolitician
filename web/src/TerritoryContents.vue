<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, shallowRef, watch } from 'vue'
import { copy } from './folio'
import { t } from './observer/locale'
import { fold } from './observer/preferences'
import { primary, territoryTabLabels, type TerritoryTab } from './territory-tabs'
import AtlasGlyph from './observer/AtlasGlyph.vue'

const props = defineProps<{ active: TerritoryTab; available: TerritoryTab[]; previous?: string }>()
const emit = defineEmits<{ select: [tab: TerritoryTab]; back: [] }>()
const bar = ref<HTMLElement>()
const input = ref<HTMLInputElement>()
const list = ref<HTMLElement>()
const trigger = ref<HTMLButtonElement>()
const open = ref(false)
const query = ref('')
const cursor = ref(0)
const canReturn = ref(false)
const maxHeight = ref(0)

type Chapter = { node: HTMLElement; title: string }
type Result = { title: string; label: string } & ({ node: HTMLElement } | { tab: TerritoryTab })
const chapters = shallowRef<Chapter[]>([])
const indicators = shallowRef<Chapter[]>([])
const title = computed(() => t(territoryTabLabels[props.active]))

// Build the index only on demand. A panel can be loaded asynchronously, and
// some chapters only exist after expanding another section or changing filters.
function collect(selector: string) {
  const nodes = bar.value?.parentElement?.querySelectorAll<HTMLElement>(selector) ?? []
  const rows: Chapter[] = []
  for (const node of nodes) {
    if (node.closest('dialog,.folio-nav,[hidden],[aria-hidden="true"]')) continue
    const text = node.dataset.chapter ?? node.textContent?.trim().replace(/\s+/g,' ')
    if (text) rows.push({ node, title: text.slice(0,100) })
  }
  return rows
}
function contents() {
  chapters.value = collect('h3,h4,details>summary')
}
const results = computed(() => {
  const term = fold(query.value)
  const terms = term.split(/\s+/)
  const items: Result[] = []
  const exact: Result[] = []
  const add = (entry: Result) => {
    const key = fold(entry.title)
    if (term && key === term) exact.push(entry)
    else if (terms.every(word => key.includes(word))) items.push(entry)
  }
  for (const row of chapters.value) add({ ...row, label: copy('Chapter','Kapitola') })
  for (const tab of props.available) {
    if (tab !== props.active && tab !== 'battle') {
      add({ tab, title:t(territoryTabLabels[tab]), label:copy('Section','Sekce') })
    }
  }
  if (term) for (const row of indicators.value) add({ ...row, label:copy('Indicator','Ukazatel') })
  return exact.concat(items)
})

function fit() {
  const parent = bar.value?.parentElement
  if (!parent || !bar.value) return
  const screen = window.visualViewport
  const bottom = screen ? screen.offsetTop + screen.height : innerHeight
  const available = Math.min(parent.getBoundingClientRect().bottom, bottom) - bar.value.getBoundingClientRect().bottom
  maxHeight.value = Math.max(48, Math.floor(available - 4))
}
// Account for long section titles and user-selected text size when jumping.
const height = new ResizeObserver(([entry]) => {
  if (!entry || !bar.value) return
  bar.value.parentElement?.style.setProperty('--contents-height', bar.value.offsetHeight + 'px')
  if (open.value) fit()
})
function readPosition() {
  const panel = bar.value?.parentElement
  canReturn.value = !!panel && panel.scrollTop > Math.min(280, panel.clientHeight * 0.65)
}
function top() {
  bar.value?.parentElement?.scrollTo(0,0)
  trigger.value?.focus({ preventScroll:true })
}
onMounted(() => {
  if (!bar.value) return
  height.observe(bar.value)
  bar.value.parentElement?.addEventListener('scroll', readPosition, { passive:true })
  readPosition()
})
onBeforeUnmount(() => {
  bar.value?.parentElement?.removeEventListener('scroll', readPosition)
  height.disconnect()
  bar.value?.parentElement?.style.removeProperty('--contents-height')
})
let observer: ResizeObserver | undefined
function outside(event: Event) {
  if (event.target instanceof Node && !bar.value?.contains(event.target)) dismiss(false)
}
function release() {
  document.removeEventListener('pointerdown', outside, true)
  document.removeEventListener('focusin', outside)
  window.visualViewport?.removeEventListener('resize', fit)
  observer?.disconnect()
}
onBeforeUnmount(release)
function search() {
  contents()
  const seen = new Set(chapters.value.map(row => row.title))
  indicators.value = collect('dt,tbody th,.ledger-strip button,.data-tile small,h5').filter(row => {
    if (seen.has(row.title)) return false
    seen.add(row.title)
    return true
  })
  open.value = true
  query.value = ''
  cursor.value = 0
  document.addEventListener('pointerdown', outside, true)
  document.addEventListener('focusin', outside)
  window.visualViewport?.addEventListener('resize', fit)
  if (bar.value?.parentElement) {
    observer = new ResizeObserver(fit)
    observer.observe(bar.value.parentElement)
  }
  void nextTick(() => {
    fit()
    input.value?.focus({ preventScroll: true })
  })
}
function escape(event: KeyboardEvent) {
  if (!open.value) return
  event.preventDefault()
  event.stopPropagation()
  dismiss(true)
}
function dismiss(restore: boolean) {
  release()
  open.value = false
  indicators.value = []
  if (restore) void nextTick(() => trigger.value?.focus({ preventScroll: true }))
}
function jump(node: HTMLElement) {
  if (!bar.value?.parentElement?.contains(node)) return
  for (let d = node.closest('details'); d; d = d.parentElement?.closest('details') ?? null) d.open = true
  void nextTick(() => {
    node.scrollIntoView({ block: 'start' })
    const focus = node.closest<HTMLElement>('button,summary') ?? node
    if (!focus.hasAttribute('tabindex') && focus.tabIndex < 0) {
      focus.tabIndex = -1
      focus.addEventListener('blur', () => focus.removeAttribute('tabindex'), { once: true })
    }
    focus.focus({ preventScroll: true })
  })
}
function chapter(select: HTMLSelectElement) {
  const row = chapters.value[select.selectedIndex - 1]
  select.selectedIndex = 0
  if (row) jump(row.node)
}
function choose(item?: Result) {
  if (!item) return
  dismiss(false)
  if ('node' in item) jump(item.node)
  else {
    const panel = bar.value?.closest('.territory-inspector')
    emit('select',item.tab)
    void nextTick(() => panel?.querySelector<HTMLElement>(
      '.territory-tab[aria-pressed=true],.territory-tab.has-active-view',
    )?.focus({ preventScroll:true }))
  }
}
watch(query, () => {
  cursor.value = 0
  list.value?.scrollTo(0,0)
})
function keydown(event: KeyboardEvent) {
  if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey) return
  if (event.key === 'Enter') {
    event.preventDefault()
    choose(results.value[cursor.value])
    return
  }
  if (!['ArrowUp','ArrowDown','PageDown','PageUp'].includes(event.key)) return
  event.preventDefault()
  const step = event.key.startsWith('Page') ? Math.max(1, Math.floor(maxHeight.value / 44) - 1) : 1
  const next = cursor.value + (event.key.endsWith('Down') ? step : -step)
  cursor.value = Math.max(0, Math.min(next, results.value.length - 1))
  void nextTick(() => list.value?.querySelector('[aria-selected=true]')?.scrollIntoView({block:'nearest'}))
}
</script>

<template>
  <div ref="bar" class="folio-nav" @keydown.esc="escape">
    <template v-if="open">
      <div class="section-search">
        <AtlasGlyph name="search" />
        <input
          ref="input" v-model="query" type="search" class="chapter-query" autocomplete="off" role="combobox" aria-expanded="true"
          :aria-label="copy('Indicator or chapter','Ukazatel nebo kapitola')" :placeholder="copy('Indicator or chapter','Ukazatel nebo kapitola')"
          aria-controls="section-matches" aria-autocomplete="list" :aria-activedescendant="results.length ? 'match-'+cursor : undefined"
          @keydown="keydown"
        >
        <span class="match-position" role="status">{{ results.length ? cursor+1 : 0 }} / {{ results.length }}</span>
        <button type="button" class="close-search" :aria-label="copy('Close search','Zavřít hledání')" @click="dismiss(true)">{{ t('Close') }}</button>
      </div>
      <div ref="list" class="section-hits" :style="{maxHeight: maxHeight+'px'}">
        <div id="section-matches" role="listbox" :aria-label="copy('Search results','Výsledky hledání')">
          <button
            v-for="(row,i) in results" :id="'match-'+i" :key="i" role="option" tabindex="-1"
            :aria-selected="cursor===i" @click="choose(row)"
          ><span>{{ row.title }}</span><small>{{ row.label }}</small></button>
        </div>
        <p v-if="!results.length" role="status">{{ copy('No matches. Try a shorter word.','Žádná shoda. Zkuste kratší výraz.') }}</p>
      </div>
    </template>
    <template v-else>
      <button v-if="previous" type="button" class="text-button previous-place" :aria-label="copy('Back to','Zpět na')+' '+previous" :title="previous" @click="emit('back')">
        <AtlasGlyph name="last" /><span>{{ previous }}</span>
      </button>
      <h3 v-if="active!=='battle' && !primary.includes(active)" class="current-topic" :title="title">{{ title }}</h3>
      <button
        ref="trigger" class="text-button find-section" :aria-label="copy('Search this territory','Hledat na území')"
        :title="copy('Search this territory','Hledat na území')" aria-haspopup="listbox" @click="search"
      ><AtlasGlyph name="search" /><span>{{ copy('Find in section','Hledat v sekci') }}</span></button>
      <select :aria-label="copy('Jump to section','Přejít na část')" @pointerdown="contents" @focus="contents" @change="chapter($event.target as HTMLSelectElement)">
        <option>{{ copy('Contents','Obsah') }}</option>
        <option v-for="(ch,i) of chapters" :key="i">{{ ch.title }}</option>
      </select>
      <button
        v-if="canReturn" class="section-top" type="button"
        :aria-label="copy('Back to top','Zpět nahoru')" :title="copy('Back to top','Zpět nahoru')" @click="top"
      ><AtlasGlyph name="last" /></button>
      <button v-else-if="active==='development' && available.includes('food')" class="text-button go-food" @click="emit('select','food')">{{ t('Food') }}<span aria-hidden="true">→</span></button>
    </template>
  </div>
</template>

<style>
.folio-nav {
  position:sticky;
  top:0;
  z-index:2;
  display:flex;
  align-items:center;
  gap:6px;
  min-height:44px;
  padding:2px 0;
  background:var(--panel);
  border-bottom:1px solid var(--ruling);
}
.folio-nav svg { width:17px; flex:none }
:root .folio-nav > button {
  display:flex; align-items:center; justify-content:center; gap:5px;
  min-width:34px; min-height:34px; padding:4px;
  font:500 var(--copy)/1.2 var(--body); white-space:nowrap; color:var(--blue-ink)
}
:root .inspector .folio-nav > button:hover { background:var(--hover) }
.folio-nav > button span { min-width:0; overflow:hidden; text-overflow:ellipsis }
.folio-nav .previous-place { max-width:32% }
:root .folio-nav > button.section-top { flex:none; border:1px solid var(--ruling); background:var(--raised) }
.folio-nav .section-top svg { transform:rotate(90deg) }
.match-position { font-size:12px; font-variant-numeric:tabular-nums; color:var(--muted); white-space:nowrap; flex:none }
@supports (animation-timeline:scroll()) {
  .folio-nav::after {
    content:''; pointer-events:none; position:absolute; inset:auto 0 -1px; height:2px; background:var(--mint);
    transform-origin:left; transform:scaleX(0); animation:reader-progress linear both; animation-timeline:scroll(nearest y)
  }
  @keyframes reader-progress { from { transform:scaleX(0) } to { transform:scaleX(1) } }
}
:root .territory-body .folio-nav h3.current-topic {
  font:700 var(--copy)/1.25 var(--body); margin:0; letter-spacing:0; min-width:0;
  color:var(--mint); overflow-wrap:anywhere; text-wrap:pretty
}
:root .folio-nav > button.find-section { color:var(--muted); justify-content:flex-start; margin-right:auto }
:root .folio-nav > :is(button,h3) ~ button.find-section { margin-left:auto; margin-right:0; justify-content:center }
:root .folio-nav select {
  flex:0 0 auto; width:clamp(calc(4.5em + 36px),23cqi,124px); min-height:34px; padding:4px 8px;
  font:500 var(--copy)/1.2 var(--body); border:1px solid var(--ruling); background-color:var(--raised); color:var(--text)
}
.folio-nav .section-search { position:relative; flex:1; display:flex; align-items:center; gap:5px; min-width:0 }
.section-search > svg { position:absolute; left:10px; color:var(--muted); pointer-events:none }
:root .folio-nav .section-search input {
  min-width:0; width:100%; min-height:38px; padding:6px 8px 6px 34px;
  background:var(--raised); border:1px solid var(--line); font-size:max(16px,var(--copy))
}
.folio-nav .chapter-query::placeholder { color:var(--muted); opacity:1 }
:root .section-search .close-search {
  flex:none; min-height:38px; font-size:var(--copy); background:none; border:none; padding:4px 6px; color:var(--mint)
}
.folio-nav .section-hits {
  position:absolute; inset:100% 0 auto; background:var(--panel); overflow:auto;
  border:1px solid var(--line); box-shadow:var(--shadow); overscroll-behavior:contain
}
:root .section-hits button {
  display:flex; align-items:baseline; gap:6px; justify-content:space-between;
  width:100%; min-height:40px; padding:10px 12px; text-align:left; font-size:var(--copy); white-space:normal;
  border:none; border-radius:0; border-bottom:1px solid var(--ruling); background:none; line-height:1.35
}
.section-hits button span { min-width:0; overflow-wrap:anywhere }
.section-hits button small { color:var(--muted); flex:none }
:root .section-hits button[aria-selected=true] { box-shadow:inset 3px 0 var(--mint); background:var(--raised) }
:root .section-hits button:hover { background:var(--hover) }
.section-hits p { padding:12px; color:var(--muted); font-size:var(--copy) }
@container (max-width:560px) {
  .folio-nav > :is(button,h3) ~ .find-section span { display:none }
  .folio-nav:has(.current-topic) .previous-place span { position:absolute; width:1px; height:1px; clip-path:inset(50%) }
}
@container (max-width:405px) {
  .folio-nav { gap:3px }
  :root .folio-nav > button, :root .folio-nav select { font-size:calc(13px * var(--reading-scale)) }
  :root .folio-nav .go-food { flex-shrink:0; padding-inline:1px }
  .folio-nav .go-food span { display:none }
  .folio-nav .chapter-query::placeholder { font-size:13px }
  /* Allow for the native arrow even when the back-to-top button appears. */
  :root .folio-nav select { width:calc(4.5em + 30px); padding-inline:4px }
  :root .folio-nav select:lang(cs) { width:max(82px,3.2em + 30px) }
  .folio-nav .match-position { font-size:11px }
  .folio-nav .section-search { gap:3px }
}
</style>
