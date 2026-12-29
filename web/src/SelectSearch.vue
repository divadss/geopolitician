<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { fold, prefs } from './observer/preferences'
import { t } from './observer/locale'
import AtlasGlyph from './observer/AtlasGlyph.vue'
import { fieldTitle, selectOption } from './country-select'

// Keep native <select> elements as the source of truth, including v-model values,
// form validation, groups and disabled options. Only long, single-choice lists open here.
type Row = { option: HTMLOptionElement; title: string; group: string; key: string; disabled: boolean; value: string }
const origin = shallowRef<HTMLSelectElement>()
const popup = ref<HTMLDialogElement>()
const field = ref<HTMLInputElement>()
const rows = shallowRef<Row[]>([])
const query = ref('')
const title = ref('')
const cursor = ref(-1)
const cs = computed(() => prefs.language === 'cs')
const searchLabel = computed(() => cs.value ? 'Hledat v seznamu' : 'Search options')
const matches = computed(() => {
  const words = fold(query.value).split(/\s+/).filter(Boolean)
  return words.length ? rows.value.filter(r => words.every(word => r.key.includes(word))) : rows.value
})
const selected = computed(() => matches.value[cursor.value])

function reveal() {
  void nextTick(() => popup.value?.querySelector('[data-current=true]')?.scrollIntoView({ block: 'nearest' }))
}
function resetCursor() {
  const preferred = query.value ? -1 : matches.value.findIndex(r => r.option.selected && !r.disabled)
  cursor.value = preferred < 0 ? matches.value.findIndex(r => !r.disabled) : preferred
  reveal()
}
watch(query, resetCursor)
function readOptions() {
  const select = origin.value
  if (!select || !select.isConnected || select.matches(':disabled')) { close(); return }
  rows.value = Array.from(select.options, option => {
    const group = option.parentElement instanceof HTMLOptGroupElement ? option.parentElement.label : ''
    const title = option.label.trim()
    const value = option.value
    const code = option.dataset.search || (/^[\w.-]{1,14}$/.test(value) ? value : '')
    return { option, title, group, value, disabled: option.matches(':disabled'), key: fold([group, title, code].join(' ')) }
  })
  resetCursor()
}
const updates = new MutationObserver(readOptions)
function close() {
  updates.disconnect()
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
  if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return
  e.preventDefault()
  const step = e.key === 'ArrowDown' ? 1 : -1
  const list = matches.value
  for (let i = cursor.value + step; i >= 0 && i < list.length; i += step) {
    if (!list[i]!.disabled) { cursor.value = i; reveal(); return }
  }
}
function activate(e: MouseEvent | KeyboardEvent) {
  const select = e.target
  if (!(select instanceof HTMLSelectElement) || select.multiple || select.size > 1 ||
      select.options.length < 10 || select.matches(':disabled') || e.defaultPrevented) return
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
  query.value = text
  readOptions()
  updates.observe(select, { childList: true, subtree: true, characterData: true, attributes: true,
    attributeFilter: ['label', 'disabled', 'value'] })
  select.focus({ preventScroll: true })
  void nextTick(() => {
    popup.value?.showModal()
    field.value?.focus()
    reveal()
  })
}
const listeners = ['mousedown', 'click', 'keydown'] as const
onMounted(() => {
  for (const event of listeners) document.addEventListener(event, activate, true)
})
onUnmounted(() => {
  for (const event of listeners) document.removeEventListener(event, activate, true)
  updates.disconnect()
})
</script>

<template>
  <Teleport to="body">
    <dialog
      v-if="origin" ref="popup" class="select-search" aria-labelledby="select-title"
      @keydown.stop @cancel.prevent="close" @click.self="close"
    >
      <div class="select-content">
        <header>
          <h3 id="select-title">{{ title }}</h3>
          <button type="button" :aria-label="t('Close')" @click="close">×</button>
        </header>
        <div class="select-query">
          <AtlasGlyph name="search" />
          <input
            ref="field" v-model="query" type="search" autocomplete="off" autofocus role="combobox"
            :placeholder="searchLabel" :aria-label="searchLabel" aria-expanded="true" aria-autocomplete="list"
            aria-controls="select-matches" :aria-activedescendant="selected && 'select-option-' + cursor" @keydown="navigate"
          >
          <small aria-live="polite">{{ matches.length }} / {{ rows.length }}</small>
        </div>
        <div id="select-matches" role="listbox" :aria-label="title">
          <div
            v-for="(row, i) of matches" :id="'select-option-' + i" :key="i" role="option"
            :aria-selected="row.option.selected" :aria-disabled="row.disabled" :data-current="cursor === i"
            @mousedown.prevent @click="choose(row)"
          >
            <span><small v-if="row.group">{{ row.group }}</small>{{ row.title }}</span>
            <b v-if="row.option.selected" aria-hidden="true">✓</b>
          </div>
          <p v-if="!matches.length">{{ cs ? 'Žádná shoda. Zkuste kratší výraz.' : 'No matches. Try a shorter search.' }}</p>
        </div>
      </div>
    </dialog>
  </Teleport>
</template>

<style scoped>
.select-search { width: min(460px, 94vw); max-width: 100vw; max-height: 92dvh; padding: 0; overflow: hidden; margin: auto }
.select-content { display: flex; flex-direction: column; height: min(495px, 88dvh); color: var(--text); font-size: calc(15px * var(--reading-scale, 1)) }
.select-content header, .select-query, [role=option] { display: flex; align-items: center; gap: 12px; justify-content: space-between }
.select-content header { padding: 10px 12px 8px 18px }
.select-content h3 { margin: 0; overflow-wrap: anywhere }
.select-content button { background: transparent; padding: 0; width: 36px; border: 0; color: var(--text); font-size: 24px }
.select-query { padding: 0 10px; margin: 0 14px 12px; background: var(--raised); border: 1px solid var(--line); color: var(--muted) }
.select-query:focus-within { border-color: var(--gold); box-shadow: inset 0 0 0 1px var(--gold) }
.select-query input:focus-visible { outline: none }
.select-query input { padding: 11px 0; min-width: 0; flex: 1; background: transparent; border: none; outline: none; color: var(--text); font-size: 16px }
.select-query input::placeholder { color: var(--muted) }
[role=listbox] { border-top: 1px solid var(--line); overflow-y: auto; overscroll-behavior: contain; flex: 1 }
[role=option] { cursor: pointer; min-height: 42px; padding: 9px 18px; border-bottom: 1px solid var(--line); overflow-wrap: anywhere }
[role=option] small { display: block; color: var(--muted) }
[role=option][data-current=true] { box-shadow: inset 3px 0 var(--gold); background: var(--raised) }
[role=option][aria-disabled=true] { opacity: .52; cursor: default }
[role=option][aria-disabled=false]:hover { background: var(--hover) }
[role=option][aria-selected=true] { color: var(--mint); font-weight: 600 }
.select-content p { padding: 0 18px; color: var(--muted) }
</style>
