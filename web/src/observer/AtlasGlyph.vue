<script setup lang="ts">
const paths = {
  refresh:'M20 5v6h-6M4 19v-6h6M5 8a8 8 0 0 1 15 3M19 16a8 8 0 0 1-15-3',
  atlas:'M2 5l7-3 6 3 7-3v17l-7 3-6-3-7 3zM9 2v17M15 5v17',
  people:'M11 20H2c0-4 2-7 6-7s6 3 6 7h-3M12 7a4 4 0 1 1-8 0 4 4 0 0 1 8 0M16 4a3 3 0 0 1 0 6M16 13q6 0 6 7h-4',
  economy:'M2 21V3M2 21h20M5 16l5-7 5 3 6-9M15 3h6v6',
  relations:'M5 7l7 12 7-12M8 5h8M8 5a3 3 0 1 1-6 0 3 3 0 1 1 6 0M22 5a3 3 0 1 1-6 0 3 3 0 1 1 6 0M15 19a3 3 0 1 1-6 0 3 3 0 1 1 6 0',
  conflicts:'M4 3l15 16M2 15l7 7M15 22l7-7M20 3L5 19M3 8V3h5M16 3h5v5',
  office:'M2 8l10-6 10 6zM5 11v7M12 11v7M19 11v7M2 21h20',
  journal:'M12 6Q8 3 2 4v15q6-1 10 2 4-3 10-2V4q-6-1-10 2v15',
  last:'M15 4l-8 8 8 8',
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
  close:'M5 5l14 14M19 5L5 19',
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
