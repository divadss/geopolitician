<script setup lang="ts">
const paths = {
  pin:'M20 10c0 5-8 12-8 12S4 15 4 10a8 8 0 1 1 16 0M15 10a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
  search:'M18 10a8 8 0 1 1-16 0 8 8 0 1 1 16 0M16 16l6 6',
  watch:'M12 2l3 6 7 1-5 5 1 7-6-3-6 3 1-7-5-5 7-1z',
  dashboard:'M3 3h7v10H3zM14 3h7v6h-7zM14 13h7v8h-7zM3 17h7v4H3z',
  news:'M5 4h16v15a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V8h3v11M9 8h8M9 12h8M9 16h4',
  rankings:'M4 20v-8h4v8zm6 0V4h4v16zm6 0V9h4v11z',
  modes:'M2 7l10-5 10 5-10 5zM2 12l10 5 10-5M2 17l10 5 10-5',
  timeline:'M3 11a9 9 0 1 1 2 7M3 5v6h6M12 7v5l4 2',
  settings:'M3 6h4m4 0h10M3 12h11m4 0h3M3 18h6m4 0h8M11 6a2 2 0 1 1-4 0 2 2 0 0 1 4 0M18 12a2 2 0 1 1-4 0 2 2 0 0 1 4 0M13 18a2 2 0 1 1-4 0 2 2 0 0 1 4 0',
  expand:'M3 9V3h6m6 0h6v6M3 15v6h6m6 0h6v-6',
  menu:'M3 6h18M3 12h18M3 18h18',
  help:'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0M9 9a3 3 0 1 1 5 2l-2 2v1m0 3h.01',
}
defineProps<{ name: keyof typeof paths }>()
</script>
<template>
  <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">
    <path :d="paths[name]" />
  </svg>
</template>
