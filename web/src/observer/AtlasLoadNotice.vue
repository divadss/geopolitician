<script setup lang="ts">
import { computed } from 'vue'
import { copy } from '../folio'
import { t } from './locale'

const props = defineProps<{
  issue:'scenarios'|'world'|'directory'|'history'|''
  missingLink?:boolean
  action:string
  confirmed:string
  retrying:boolean
  archive:boolean
}>()
defineEmits<{ retry:[]; live:[]; dismiss:[] }>()
const title = computed(() => {
  switch (props.issue) {
    case 'scenarios': return copy('Unable to open the atlas','Atlas se nepodařilo otevřít')
    case 'world': return props.archive
      ? copy('This snapshot could not be loaded','Uložený stav se nepodařilo načíst')
      : copy('Unable to update the world','Stav světa se nepodařilo načíst')
    case 'directory': return copy('The list of places is unavailable','Seznam míst se nepodařilo načíst')
    case 'history': return copy('Saved dates are unavailable','Seznam uložených dat není dostupný')
    default: return props.missingLink && !props.action
      ? copy('This atlas link is unavailable','Tento odkaz do atlasu není dostupný')
      : copy('Action not confirmed','Akci se nepodařilo potvrdit')
  }
})
</script>

<template>
  <div v-if="issue || action || missingLink" class="atlas-notice" :class="{ 'notice-start':!confirmed }" role="alert">
    <strong>{{ title }}</strong>
    <p v-if="issue==='world' && confirmed">
      {{ copy('Last confirmed date','Poslední potvrzené datum') }} · {{ confirmed }}
    </p>
    <p v-else-if="issue==='scenarios' || issue==='world'">{{ copy('Check your connection and try again.','Zkontrolujte připojení a zkuste to znovu.') }}</p>
    <p v-else-if="issue==='directory' || issue==='history'">{{ copy('You can continue browsing the map.','Mapu můžete dál prohlížet.') }}</p>
    <p v-else-if="action">{{ t(action) }}</p>
    <p v-else>{{ copy('Choose another place on the map.','Vyberte jiné místo na mapě.') }}</p>
    <div>
      <button v-if="issue" type="button" class="primary" :disabled="retrying" @click="$emit('retry')">
        {{ retrying ? copy('Loading…','Načítání…') : copy('Try again','Zkusit znovu') }}
      </button>
      <button v-if="issue==='world' && archive" type="button" @click="$emit('live')">{{ copy('Back to live','Zpět do současnosti') }}</button>
      <button v-if="!issue" type="button" @click="$emit('dismiss')">{{ t('Close') }}</button>
    </div>
  </div>
  <div v-else class="atlas-loading" role="status">
    <img alt="" width="24" height="24" src="/meridian.svg">
    {{ copy('Opening the atlas…','Načítání atlasu…') }}
  </div>
</template>

<style scoped>
.atlas-notice,.atlas-loading {
  position:fixed; z-index:6; background:var(--panel); color:var(--text); box-shadow:var(--shadow);
  border:1px solid var(--line); font-size:15px; line-height:1.4
}
.atlas-notice {
  left:12px; bottom:min(38vh,calc(var(--lower-height,56px) + 10px)); padding:12px 16px;
  width:min(394px,100vw - 24px); border-inline-start:4px solid var(--bad); overflow-wrap:anywhere;
  max-height:calc(100dvh - var(--toolbar-top,60px) - 93px); overflow:auto;
}
.atlas-notice strong { font:600 19px/1.2 var(--serif) }
.atlas-notice p { margin:5px 0 10px; color:var(--muted) }
.atlas-notice > div { display:flex; flex-wrap:wrap; gap:5px }
.atlas-notice button { min-height:42px; font-size:14px; padding:6px 12px }
.notice-start,.atlas-loading { left:50%; top:50%; bottom:auto; transform:translate(-50%,-50%) }
.atlas-loading {
  display:flex; align-items:center; gap:10px; pointer-events:none; padding:10px 14px; max-width:calc(100vw - 24px);
  background:var(--ink); color:var(--ivory); border-color:#60767e; animation:atlas-wait .5s step-end
}
@keyframes atlas-wait { from { opacity:0 } to { opacity:1 } }
.inspector-modal .atlas-notice:not(.notice-start) { bottom:8px; max-height:45dvh }
@media (max-height:430px) {
  .atlas-notice { bottom:5px; max-height:calc(100dvh - var(--toolbar-top,60px) - 15px); padding:8px 12px }
  .notice-start { bottom:auto; top:55% }
}
</style>
