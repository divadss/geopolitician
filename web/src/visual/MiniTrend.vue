<script setup lang="ts">
import {linePath} from './history'
import {copy} from '../folio'
defineProps<{values:number[]}>()
</script>
<template>
  <svg v-if="values.length>1" viewBox="0 0 76 26" width="57" height="19" role="img" :aria-label="copy('Monthly trend','Měsíční vývoj')" style="color:var(--blue-ink);vertical-align:middle;margin-right:5px">
    <polyline :points="linePath(values)" fill="none" stroke="currentColor" stroke-width="2" />
  </svg>
</template>
