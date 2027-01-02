<script setup lang="ts">
import { ref, useId, onBeforeUnmount, nextTick } from 'vue'
import { tx } from '../states/catalog'
defineProps<{title:string; plain?:boolean}>()
const id=useId()
const table=ref(false)
const modal=ref<HTMLDialogElement>()
const wide=ref(false)
const expander=ref<HTMLButtonElement>()
function toggle(){
 if(wide.value)modal.value?.close()
 else {
   modal.value?.showModal()
   wide.value=true
   void nextTick(()=>expander.value?.focus({preventScroll:true}))
 }
}
function restore(){
 wide.value=false
 void nextTick(()=>expander.value?.focus({preventScroll:true}))
}
onBeforeUnmount(()=>modal.value?.close())
</script>
<template>
  <div class="viz-anchor">
    <dialog ref="modal" class="viz-dialog" :aria-label="title" @close="restore" @keydown.esc.stop @click.stop />
    <Teleport :to="modal ?? 'body'" :disabled="!wide">
      <section class="atlas-viz" :aria-labelledby="id">
        <div class="viz-head">
          <b :id="id">{{ title }}</b>
          <button v-if="!plain" type="button" :aria-pressed="table" @click="table=!table">{{ table?tx('Graph','Graf'):tx('Table','Tabulka') }}</button>
          <button ref="expander" type="button" :aria-label="wide?tx('Close chart','Zavřít graf'):tx('Expand chart','Zvětšit graf')" @click="toggle">
            <svg width="16" height="16" viewBox="0 0 16 16" stroke="currentColor" stroke-width="1.5" fill="none" aria-hidden="true"><path :d="wide?'M2 2l12 12M14 2L2 14':'M1 6V1h5m4 0h5v5m0 4v5h-5m-4 0H1v-5'" /></svg>
          </button>
        </div>
        <slot :table="table" :wide="wide" />
      </section>
    </Teleport>
  </div>
</template>
<style>
.viz-anchor,.atlas-viz{min-width:0;max-width:100%;width:100%;box-sizing:border-box}
:root .viz-dialog{width:min(96vw,1080px);max-width:96vw;height:fit-content;min-height:0;max-height:92dvh;inset:0;margin:auto;padding:clamp(12px,3vw,34px);background:var(--panel);color:var(--text);border:1px solid var(--line);overflow:auto;overscroll-behavior:contain}
:root .viz-dialog:not([open]){display:none}
.viz-dialog::backdrop{background:#0b1c25ba}
.atlas-viz{container-type:inline-size;margin:12px 0 18px;font:14px/1.45 var(--body);font-variant-numeric:tabular-nums;overflow-wrap:anywhere;color:var(--text);text-align:left}
.viz-head{display:flex;align-items:center;gap:4px;padding-block:6px;border-block:1px solid var(--line);margin-bottom:10px}
.viz-head>b{flex:1;font-family:var(--serif);font-size:17px}
.viz-dialog .viz-head{position:sticky;top:0;z-index:2;background:var(--panel);box-shadow:0 -36px var(--panel)}
:root .atlas-viz button{font:inherit;color:inherit;min-width:0;height:auto;min-height:36px;max-width:100%;border:1px solid transparent;box-shadow:none;background:none;border-radius:2px;white-space:normal;overflow-wrap:anywhere;cursor:pointer;padding:5px 7px;letter-spacing:normal}
:root .atlas-viz button:hover,:root .atlas-viz button[aria-pressed=true]{background:var(--raised);border-color:var(--line)}
:root .atlas-viz .viz-head button{font-size:13px;color:var(--mint)}
.atlas-viz small{color:var(--muted);font-size:12px;line-height:1.45}
.atlas-viz svg{vertical-align:middle;max-width:100%}
.atlas-viz .viz-split{display:grid;align-items:center;gap:14px;min-width:0}
@container(min-width:480px){.atlas-viz .viz-split{grid-template-columns: minmax(0,1fr) minmax(0,1fr);gap:18px}}
.atlas-viz .viz-key{display:inline-block;width:10px;height:10px;border-radius:50%;margin-right:5px;flex-shrink:0;box-shadow:0 0 0 1px #9995}
.atlas-viz .viz-hint{min-height:1.45em;margin-top:8px;display:block}
@media(pointer:coarse){:root .atlas-viz button{min-height:44px}}
</style>
