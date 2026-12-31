<script setup lang="ts">
import { computed, ref } from 'vue'
import { copy } from './folio'
import { t } from './observer/locale'
import { atlasAddress, type AtlasLink } from './atlas-link'
import { territoryTabLabels } from './territory-tabs'
import TerritoryIcon from './TerritoryIcon.vue'

const props = defineProps<AtlasLink & { name:string; when:string }>()
const label = computed(() => copy('Link to this section','Odkaz na tuto sekci'))
const dialog = ref<HTMLDialogElement>()
const field = ref<HTMLTextAreaElement>()
const result = ref<'copied'|'manual'>()
const address = computed(() => atlasAddress(new URL(location.href),props))
let attempt = 0

function open() {
  result.value = undefined
  dialog.value?.showModal()
}
async function write() {
  const request = ++attempt
  try {
    await navigator.clipboard.writeText(address.value)
    if (attempt === request) result.value = 'copied'
  } catch {
    // Clipboard access may be unavailable on HTTP or blocked by the browser.
    if (request !== attempt || !dialog.value?.open) return
    result.value = 'manual'
    field.value?.focus()
    field.value?.select()
  }
}
</script>

<template>
  <button type="button" class="territory-action section-link" :aria-label="label" :title="label" aria-haspopup="dialog" @click="open">
    <TerritoryIcon name="link" />
  </button>
  <Teleport to="body">
    <dialog ref="dialog" class="atlas-link" aria-labelledby="atlas-link-title" @close="attempt++">
      <header>
        <h2 id="atlas-link-title">{{ label }}</h2>
        <button type="button" :aria-label="t('Close')" @click="dialog?.close()">×</button>
      </header>
      <strong>{{ name }} · {{ t(territoryTabLabels[section]) }}</strong>
      <p>{{ date ? copy('Saved date','Uložené datum') + ' · ' + when :
        copy('Opens the latest state of the world.','Otevře aktuální stav světa.') }}</p>
      <textarea ref="field" rows="4" readonly dir="ltr" spellcheck="false" :aria-label="label" :value="address" @focus="field?.select()" @click="field?.select()" />
      <p role="status">
        <template v-if="result==='copied'">{{ copy('Link copied','Odkaz zkopírován') }}</template>
        <template v-if="result==='manual'">{{ copy('Use Copy on the selected text.','U označeného textu zvolte Kopírovat.') }}</template>
      </p>
      <button type="button" class="primary" autofocus @click="write">{{ copy('Copy link','Zkopírovat odkaz') }}</button>
    </dialog>
  </Teleport>
</template>

<style scoped>
.atlas-link {
  inline-size: min(440px, 100vw - 24px);
  max-inline-size: calc(100vw - 24px);
  max-block-size: calc(100dvh - 24px);
  padding: 14px 18px 18px;
  background: var(--panel);
  border: 1px solid var(--line);
  color: var(--text);
  overflow-wrap: anywhere;
  font-size: calc(15px * var(--reading-scale));
}
.atlas-link::backdrop { background: #0c202a88; }
header { display: flex; align-items: center; gap: 8px; margin-block-end: 14px; padding-block-end: 8px; border-bottom: 1px solid var(--line); }
h2 { flex: 1; margin: 0; font-size: min(1.25em, 6.3vw); }
button { min-height: 42px; }
header button { min-width: 42px; font-size: 21px; }
p { margin: 4px 0 12px; color: var(--muted); line-height: 1.35; }
textarea {
  display: block;
  width: 100%;
  field-sizing: content;
  min-height: calc(2lh + 18px);
  max-height: min(8lh, 32dvh);
  padding: 8px;
  resize: none;
  word-break: break-all;
  font: inherit;
  font-size: max(16px, .95em);
  line-height: 1.35;
  color: var(--text);
  background: var(--raised);
  border: 1px solid var(--line);
}
[role=status] { min-height: 1lh; margin: 5px 0; color: var(--text); font-weight: 600; }
.primary { width: 100%; }
@media (max-height: 420px) {
  .atlas-link { padding-block: 6px 10px; }
  header { margin-block-end: 8px; padding-block-end: 3px; }
  p { margin: 3px 0 6px; }
}
</style>
