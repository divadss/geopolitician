<script setup lang="ts">
import { computed } from 'vue'
import { t } from './locale'
const props = defineProps<{ values: number[]; label: string }>()
const points = computed(() => {
  const v = props.values
  const lo = Math.min(...v)
  const span = Math.max(...v) - lo
  return v.map((n,i) => [i * 160 / (v.length - 1), span ? 38 - (n - lo) / span * 34 : 21].join(',')).join(' ')
})
</script>
<template>
  <svg v-if="values.length > 1" class="spark" viewBox="0 0 160 42" preserveAspectRatio="none" role="img" :aria-label="t(label)+' · '+t('Monthly trend')">
    <polygon :points="'0,42 ' + points + ' 160,42'" fill="currentColor" opacity=".12" />
    <polyline :points="points" fill="none" stroke="currentColor" stroke-width="2" vector-effect="non-scaling-stroke" />
  </svg>
</template>
