<script setup lang="ts">
import { drawFlag, type Flag } from './flags'
defineProps<{ flag: Flag }>()
</script>

<template>
  <svg class="state-flag" viewBox="0 0 640 480" aria-hidden="true">
    <path v-for="part in drawFlag(flag)" :key="part.d" :d="part.d" :fill="part.fill" />
  </svg>
</template>
