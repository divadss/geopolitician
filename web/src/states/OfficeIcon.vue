<script setup lang="ts">
import { paths, type OfficeSymbol } from './officeIcons'

defineProps<{ name: OfficeSymbol }>()
</script>

<template>
  <svg
    class="office-icon" aria-hidden="true" focusable="false" width="18" height="18" viewBox="0 0 24 24"
    fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"
  >
    <path :d="paths[name]" />
  </svg>
</template>
