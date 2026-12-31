<script lang="ts">
export type AtlasTarget = 'country' | 'map' | 'panel' | 'timeline'
</script>

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { copy } from '../folio'
import { prefs } from './preferences'
import Glyph from './AtlasGlyph.vue'

defineProps<{ panel:boolean; clock:boolean; shortcut:string }>()
const emit = defineEmits<{ jump:[target:AtlasTarget]; search:[] }>()
const first = ref<HTMLButtonElement>()
onMounted(() => first.value?.focus({ preventScroll:true }))
</script>

<template>
  <div class="key-guide">
    <h3>{{ copy('Jump to','Přejít na') }}</h3>
    <div class="targets">
      <button ref="first" @click="emit('jump','map')"><Glyph name="atlas" />{{ copy('Map','Mapu') }}</button>
      <button @click="emit('jump','country')"><Glyph name="pin" />{{ copy('Country picker','Výběr země') }}</button>
      <button v-if="panel" @click="emit('jump','panel')"><Glyph name="dashboard" />{{ copy('Open detail','Otevřený detail') }}</button>
      <button @click="emit('jump','timeline')"><Glyph name="news" />{{ copy('Bottom bar','Spodní lištu') }}</button>
    </div>
    <button class="find" @click="emit('search')"><Glyph name="search" />{{ copy('Search atlas','Hledat v atlasu') }} <kbd>{{ shortcut }}</kbd></button>
    <h3>{{ copy('With the map focused','Když je vybraná mapa') }}</h3>
    <dl>
      <div><dt>{{ copy('Move around the map','Posun mapy') }}</dt><dd><kbd>← ↑ ↓ →</kbd></dd></div>
      <div><dt>{{ copy('Zoom in or out','Přiblížení a oddálení') }}</dt><dd><kbd>+</kbd> <kbd>−</kbd></dd></div>
      <div v-if="clock"><dt>{{ copy('Pause or resume the shared clock','Pozastavit nebo spustit společný čas') }}</dt><dd><kbd>{{ copy('Space','Mezerník') }}</kbd></dd></div>
      <div><dt>{{ copy('Close or go back','Zavřít nebo zpět') }}</dt><dd><kbd>Esc</kbd></dd></div>
    </dl>
    <label>
      <input v-model="prefs.singleKeys" type="checkbox">
      {{ copy('Single-key shortcuts','Zkratky jednou klávesou') }}
    </label>
    <dl v-if="prefs.singleKeys">
      <div><dt>{{ copy('Show this guide','Zobrazit tuto nápovědu') }}</dt><dd><kbd>?</kbd></dd></div>
      <div><dt>{{ copy('Hold to hide markers','Podržet pro skrytí značek') }}</dt><dd><kbd>H</kbd></dd></div>
      <div><dt>{{ copy('Restore the previous layer selection','Vrátit předchozí výběr vrstev') }}</dt><dd><kbd>V</kbd></dd></div>
    </dl>
    <p v-else>{{ copy('Open this guide from Preferences at any time.','Nápovědu kdykoliv otevřete v Nastavení.') }}</p>
  </div>
</template>

<style scoped>
.key-guide { font-size:var(--copy); line-height:1.35 }
.key-guide h3 { font:600 19px/1.2 var(--serif); margin:18px 0 8px }
.key-guide h3:first-child { margin-top:0 }
.targets { display:flex; flex-wrap:wrap; gap:6px }
.targets button { flex:1 1 144px }
.targets:has(:nth-child(4)) button { flex-basis:172px }
.key-guide button,.key-guide label { display:flex; text-align:left; align-items:center; gap:9px; min-height:42px; white-space:normal; line-height:1.25 }
.key-guide svg { flex:none; color:var(--mint) }
.key-guide .find { width:100%; margin-top:6px }
.find kbd { margin-left:auto }
.key-guide label { font-weight:600; cursor:pointer; margin-top:8px }
.key-guide dl,.key-guide dd,.key-guide dt { margin:0 }
.key-guide dt { font-size:14px; color:var(--text); font-weight:400 }
.key-guide dl>div { display:flex; border-bottom:0; align-items:center; justify-content:space-between; gap:10px; padding:6px 0; border-top:1px solid var(--line) }
.key-guide dd { white-space:nowrap }
.key-guide kbd { display:inline-block; min-width:26px; padding:2px 6px; border:1px solid var(--line); border-bottom-width:2px; background:var(--panel); font:600 14px/1.3 system-ui; text-align:center; white-space:nowrap }
.key-guide p { color:var(--muted); margin:4px 0 }
</style>
