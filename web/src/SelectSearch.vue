<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { countrySearchKey, fold } from './observer/preferences'
import { regionCodes } from './observer/region-codes'
import { useVisibleFlags } from './observer/visible-flags'
import type { AtlasCountry } from './api'
import { flagAsset } from './map-assets'
import { copy } from './folio'
import { t } from './observer/locale'
import AtlasGlyph from './observer/AtlasGlyph.vue'
import { fieldTitle, selectOption } from './country-select'

// Keep native <select> elements as the source of truth, including v-model values,
// form validation, groups and disabled options. Only long, single-choice lists open here.
type Row = {
  option: HTMLOptionElement; title: string; group: string; key: string; disabled: boolean; value: string
  name: string; code: string; shortCode: string; country?: AtlasCountry
}
const props = defineProps<{ countries: AtlasCountry[] }>()
const { visibleFlags, vBadge } = useVisibleFlags()
const origin = shallowRef<HTMLSelectElement>()
const popup = ref<HTMLDialogElement>()
const field = ref<HTMLInputElement>()
const rows = shallowRef<Row[]>([])
const query = ref('')
const title = ref('')
const cursor = ref(-1)
const group = ref('')
const filters = computed(() => [...new Set(rows.value.map(r => r.group).filter(Boolean))])
const countryList = computed(() => rows.value.some(r => r.country))
const list = ref<HTMLElement>()
const searchLabel = computed(() => copy('Search options', 'Hledat v seznamu'))
const matches = computed(() => {
  const available = group.value ? rows.value.filter(r => r.group === group.value) : rows.value
  const term = fold(query.value)
  if (!term) return available
  const words = term.split(/\s+/)
  // Two-letter codes can occur inside many names. "US" must choose the United
  // States before Australia, even in a Czech list ordered by the local name.
  const rank = (r: Row) => {
    if (r.code === term || r.shortCode === term) return 0
    if (r.name === term) return 1
    if (r.name.startsWith(term)) return 2
    return 3
  }
  return available.filter(r => words.every(word => r.key.includes(word))).sort((a, b) => rank(a) - rank(b))
})
const selected = computed(() => matches.value[cursor.value])

function reveal(block: ScrollLogicalPosition = 'nearest') {
  void nextTick(() => popup.value?.querySelector('[data-current=true]')?.scrollIntoView({ block }))
}
function resetCursor() {
  const preferred = query.value || group.value ? -1 : matches.value.findIndex(r => r.option.selected && !r.disabled)
  cursor.value = preferred < 0 ? matches.value.findIndex(r => !r.disabled) : preferred
  reveal('center')
}
watch([query, group], resetCursor)
function clear() {
  query.value = group.value = ''
  field.value?.focus()
}
function fitKeyboard() {
  if (!popup.value || !window.visualViewport) return
  const viewport = window.visualViewport
  popup.value.style.setProperty('--select-height', viewport.height + 'px')
  popup.value.style.setProperty('--select-top', viewport.offsetTop + 'px')
  reveal()
}
function readOptions() {
  const select = origin.value
  if (!select || !select.isConnected || select.matches(':disabled')) { close(); return }
  const directory = select.closest('.country-field') ? new Map(props.countries.map(c => [c.id, c])) : undefined
  rows.value = Array.from(select.options).filter(option => !option.hidden && !option.parentElement?.hidden).map(option => {
    const group = option.parentElement instanceof HTMLOptGroupElement ? option.parentElement.label : ''
    const title = option.label.trim()
    const value = option.value
    const country = directory?.get(option.dataset.country ?? value)
    const code = fold(country?.id ?? (/^[\w.-]{1,14}$/.test(value) ? value : ''))
    const shortCode = country ? fold(regionCodes[country.id] ?? '') : ''
    const key = fold([group, title, code, option.dataset.search, country && countrySearchKey(country),
      ...(country?.aliases ?? [])].join(' '))
    return { option, title, group, value, disabled: option.matches(':disabled'), key, code, shortCode, country, name: fold(title) }
  })
  if (!filters.value.includes(group.value)) group.value = ''
  resetCursor()
}
const updates = new MutationObserver(readOptions)
function close() {
  updates.disconnect()
  window.visualViewport?.removeEventListener('resize', fitKeyboard)
  popup.value?.close()
  origin.value = undefined
  rows.value = []
}
function choose(row?: Row) {
  const select = origin.value
  if (!select || !row || row.disabled) return
  const option = row.option
  if (option.value !== row.value || !selectOption(select, option)) { readOptions(); return }
  close()
}
function navigate(e: KeyboardEvent) {
  if (e.isComposing) return
  if (e.key === 'Escape') { e.preventDefault(); close(); return }
  if (e.key === 'Enter') { e.preventDefault(); choose(selected.value); return }
  if (e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return
  const edge = !query.value && (e.key === 'Home' || e.key === 'End')
  const page = e.key === 'PageDown' || e.key === 'PageUp'
  if (!edge && !page && e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
  e.preventDefault()
  const step = e.key === 'ArrowDown' || e.key === 'PageDown' || e.key === 'Home' ? 1 : -1
  let remaining = page ? Math.max(1, Math.floor((list.value?.clientHeight ?? 0) / 46) - 1) : 1
  const start = edge ? (step > 0 ? 0 : matches.value.length - 1) : cursor.value + step
  for (let i = start; i >= 0 && i < matches.value.length; i += step) {
    if (matches.value[i]!.disabled) continue
    cursor.value = i
    if (--remaining === 0) break
  }
  reveal()
}
function activate(e: MouseEvent | KeyboardEvent) {
  const select = e.target
  if (!(select instanceof HTMLSelectElement) || select.multiple || select.size > 1 ||
      select.options.length < 10 || select.hasAttribute('data-native-picker') || select.matches(':disabled') || e.defaultPrevented) return
  let text = ''
  if (e instanceof KeyboardEvent) {
    if (e.ctrlKey || e.metaKey || e.isComposing) return
    if (e.key.length === 1 && e.key !== ' ' && !e.altKey) text = e.key
    else if (!['Enter', ' ', 'ArrowDown', 'ArrowUp', 'F4'].includes(e.key)) return
  } else if (e.button !== 0) return
  e.preventDefault()
  if (origin.value) return
  title.value = fieldTitle(select) || searchLabel.value
  origin.value = select
  group.value = ''
  query.value = text
  readOptions()
  updates.observe(select, { childList: true, subtree: true, characterData: true, attributes: true,
    attributeFilter: ['label', 'disabled', 'value', 'hidden', 'data-search', 'data-country'] })
  select.focus({ preventScroll: true })
  void nextTick(() => {
    if (origin.value !== select) return
    popup.value?.showModal()
    fitKeyboard()
    window.visualViewport?.addEventListener('resize', fitKeyboard)
    field.value?.focus()
    reveal('center')
  })
}
const listeners = ['mousedown', 'click', 'keydown'] as const
onMounted(() => {
  for (const event of listeners) document.addEventListener(event, activate, true)
})
onUnmounted(() => {
  for (const event of listeners) document.removeEventListener(event, activate, true)
  updates.disconnect()
  window.visualViewport?.removeEventListener('resize', fitKeyboard)
})
</script>

<template>
  <Teleport to="body">
    <dialog
      v-if="origin" ref="popup" class="select-search" aria-labelledby="select-title"
      @keydown.stop @cancel.prevent="close" @click.self="close"
    >
      <div class="select-content">
        <header role="none">
          <h3 id="select-title">{{ title }}</h3>
          <button type="button" :aria-label="t('Close')" @click="close">×</button>
        </header>
        <div class="select-query">
          <AtlasGlyph name="search" />
          <input
            ref="field" v-model="query" type="search" autocomplete="off" autofocus role="combobox"
            :placeholder="countryList ? copy('Name or code', 'Název nebo kód') : searchLabel" :aria-label="searchLabel" aria-expanded="true" aria-autocomplete="list"
            aria-controls="select-matches" :aria-activedescendant="selected && 'select-option-' + cursor" @keydown="navigate"
          >
          <small role="status" aria-atomic="true">{{ matches.length }} / {{ rows.length }}</small>
        </div>
        <div v-if="filters.length > 1" class="select-group">
          <label for="select-category">{{ copy('Category', 'Kategorie') }}</label>
          <select id="select-category" v-model="group" data-native-picker>
            <option value="">{{ copy('All categories', 'Všechny kategorie') }}</option>
            <option v-for="name in filters" :key="name" :value="name">{{ name }}</option>
          </select>
        </div>
        <div id="select-matches" ref="list" role="listbox" :aria-label="title">
          <template v-for="(row, i) of matches" :key="row.option.index + ':' + row.value">
            <div v-if="!group && row.group && matches[i-1]?.group !== row.group" class="section" aria-hidden="true">{{ row.group }}</div>
            <div
              :id="'select-option-' + i" role="option" :aria-label="row.group ? row.group + ' · ' + row.title : undefined"
              :aria-selected="row.option.selected" :aria-disabled="row.disabled" :data-current="cursor === i"
              @mousedown.prevent @click="choose(row)"
            >
              <svg v-if="row.country?.flag" v-badge :data-row="row.option.index" viewBox="0 0 640 480" aria-hidden="true">
                <use v-if="visibleFlags.has(row.option.index)" :href="flagAsset(row.country.flag, row.country.flagSprite)" width="100%" height="100%" />
              </svg>
              <span>{{ row.title }}</span>
              <b v-if="row.option.selected" aria-hidden="true">✓</b>
              <small v-if="row.country && !row.title.includes('(' + row.country.id + ')')" aria-hidden="true">{{ row.country.id }}</small>
            </div>
          </template>
        </div>
        <div v-if="!matches.length" class="no-matches">
          <p>{{ copy('No matches. Try a shorter search.', 'Žádná shoda. Zkuste kratší výraz.') }}</p>
          <button type="button" @click="clear">{{ copy('Clear filters', 'Vymazat filtry') }}</button>
        </div>
        <footer v-else role="none">
          <span><kbd>↑</kbd><kbd>↓</kbd> {{ copy('Move', 'Pohyb') }}</span>
          <span><kbd>Enter</kbd> {{ copy('Select', 'Vybrat') }}</span>
          <span><kbd>Esc</kbd> {{ copy('Close', 'Zavřít') }}</span>
        </footer>
      </div>
    </dialog>
  </Teleport>
</template>

<style scoped>
.select-search {
  --room:min(96dvh, var(--select-height, 100dvh));
  width:min(490px,96vw); max-width:100vw; max-height:var(--room); padding:0; overflow:hidden;
  inset-inline:0; bottom:auto; margin:0 auto; top:calc(var(--select-top,0px) + (var(--select-height,100dvh) - min(560px,var(--room) - 6px)) / 2);
  background:var(--panel); color:var(--text); box-shadow:0 12px 64px #0008;
}
.select-search::backdrop { background:#060f18ad }
.select-content { display:flex; flex-direction:column; height:min(560px, var(--room) - 6px); font-size:calc(15px * var(--reading-scale, 1)) }
.select-content header,.select-query,.select-group,[role=option],footer { display:flex; align-items:center; gap:10px; justify-content:space-between }
.select-content header { padding:10px 14px 8px }
.select-content h3 { font:600 1.24em/1.2 var(--serif); margin:0; overflow-wrap:anywhere; max-height:2.4em; overflow:auto }
.select-content button { background:var(--raised); color:var(--text); border:1px solid var(--line); cursor:pointer; padding:6px; min-height:36px }
.select-content button:hover { color:var(--mint); border-color:currentColor }
.select-content header button { font:20px/1 sans-serif; min-width:36px }
.select-query { margin:0 14px 12px; padding:0 10px; background:var(--raised); border:1px solid var(--line); color:var(--muted) }
.select-query:focus-within { outline:2px solid var(--gold); outline-offset:-1px }
.select-query small { font-size:13px; white-space:nowrap; font-variant-numeric:tabular-nums }
.select-content .select-query input[type=search] { padding:10px 0; min-width:0; flex:1; background:transparent; border:none; outline:none; color:var(--text); font-size:16px }
.select-query input::placeholder { color:var(--muted); opacity:1 }
.select-group { padding:0 14px 10px; font-size:14px; color:var(--muted) }
.select-group select { font-size:15px; padding:6px; min-width:0; flex:1; background:var(--raised); color:var(--text); border:1px solid var(--line) }
[role=listbox] { border-top:1px solid var(--line); overflow-y:auto; overscroll-behavior:contain; flex:1; scroll-padding-block:4px }
[role=listbox]:empty { flex:none }
[role=listbox]:has(.section) { scroll-padding-block-start:34px }
.section { position:sticky; top:0; color:var(--muted); background:var(--raised); font-size:13px; font-weight:600; padding:6px 15px; border-bottom:1px solid var(--line) }
[role=option] { cursor:pointer; min-height:44px; padding:8px 15px; border-bottom:1px solid var(--line); overflow-wrap:anywhere }
[role=option] span { flex:1 }
[role=option] small { font:600 12px monospace; color:var(--muted); letter-spacing:.04em; max-width:25% }
[role=option] svg { width:24px; height:18px; outline:1px solid var(--line); flex:none }
[role=option][data-current=true] { box-shadow:inset 4px 0 var(--gold); background:var(--raised) }
[role=option][aria-disabled=true] { opacity:.58; cursor:default }
[role=option][aria-disabled=false]:hover { background:var(--hover) }
[role=option][aria-selected=true] { color:var(--mint); font-weight:600 }
.no-matches { padding:14px; color:var(--muted); overflow:auto; font-size:14px }
.no-matches p { margin:0 0 10px }
footer { color:var(--muted); font-size:13px; padding:10px 14px; border-top:1px solid var(--line) }
kbd { font:inherit; border:1px solid var(--line); padding:1px 5px; background:var(--raised); color:var(--text) }
@media (max-width:480px), (pointer:coarse), (max-height:540px) {
  footer { display:none }
  .select-group select { font-size:16px }
  .select-content header button { min-width:40px; min-height:40px }
  .select-content header { padding:6px 10px }
  .select-query { margin:0 10px 9px; gap:6px }
  .select-group { padding:0 10px 8px }
  [role=option] { min-height:46px; padding-inline:12px }
}
@media (max-height:410px) and (min-width:520px) {
  .select-search { width:min(680px,96vw) }
  .select-content { display:grid; grid-template-columns: minmax(0, 4fr) minmax(0, 5fr); grid-template-rows:auto minmax(0,1fr) }
  .select-content:has(.select-group) { grid-template-rows:auto auto minmax(0,1fr) }
  .select-group,[role=listbox],.no-matches { grid-column:1 / -1 }
  [role=listbox]:empty { display:none }
  .select-query { margin:6px 10px }
}
</style>
