<script setup lang="ts">
import {computed} from 'vue'
import {t} from './observer/locale'
import {numberFormat} from './format'
const props=defineProps<{rows:[string,number][];unit?:string}>()
const max=computed(()=>Math.max(.000001,...props.rows.map(r=>r[1])))
const compact=numberFormat({maximumSignificantDigits:4})
</script>
<template>
  <div class="balance-bars">
    <div v-for="[label,value] in rows" :key="label">
      <span>{{ t(label) }}</span>
      <span class="scale"><i :style="{width:100*Math.max(0,value)/max+'%'}" /></span>
      <b>{{ compact.format(value) }} {{ unit }}</b>
    </div>
  </div>
</template>
<style scoped>
.balance-bars{margin:12px 0}
.balance-bars>div{display:grid;grid-template-columns: minmax(0,1.3fr) 1fr minmax(0,1fr);align-items:center;font-size:var(--caption);gap:8px;margin:6px 0}
.scale{background:var(--raised);height:7px}
i{display:block;height:100%;background:#428581}
div:nth-child(even)>span>i{background:#bc8149}
b{text-align:end}
</style>
