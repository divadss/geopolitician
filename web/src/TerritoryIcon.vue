<script lang="ts">
const paths = {
  technology: 'M6 6h12v12H6zM9 2v4m6-4v4M9 18v4m6-4v4M2 9h4m-4 6h4m12-6h4m-4 6h4M10 10h4v4h-4z',
  terrain: 'M2 19 10 4l5 10 3-6 5 11H2ZM7 10l3 2 3-2',
  overview: 'M3 3h7v10H3zM14 3h7v6h-7zM3 17h7v4H3zM14 13h7v8h-7z',
  economy: 'M4 20v-6m6 6V10m6 10v-4m5 4V9M3 9l6-5 6 6 6-7m-5 0h5v5',
  politics: 'M2 9l10-6 10 6H2zm4 3v6m4-6v6m4-6v6m4-6v6M3 21h18',
  diplomacy: 'M21.5 12a9.5 9.5 0 1 1-19 0 9.5 9.5 0 1 1 19 0ZM2.5 12h19M12 2.5c-5.5 5-5.5 14 0 19 5.5-5 5.5-14 0-19Z',
  military: 'M12 2l8 3v6q0 7-8 11-8-4-8-11V5zM8 11l4-3 4 3m-8 4 4-3 4 3',
  more: 'M3 3h7v7H3zM14 3h7v7h-7zM3 14h7v7H3zM14 17.5h7m-3.5-3.5v7',
  profile: 'M2 6l6-3 8 3 6-3v15l-6 3-8-3-6 3zM8 3v15m8-12v15',
  development: 'M12 21v-6Q12 4 22 4q0 11-10 11ZM12 17Q1 17 2 8q6 0 9 5M6 21h12',
  services: 'M2 9l10-5 10 5-10 5zM6 11v6q6 5 12 0v-6m4-2v8',
  safety: 'M12 2l8 3v6q0 7-8 11-8-4-8-11V5zm-4 9 3 3 5-6',
  tax: 'M5 2l3 2 4-2 4 2 3-2v20l-3-2-4 2-4-2-3 2zM9 15l6-6M9 9h.4m5.2 6h.4',
  energy: 'M14 2 4 14h7l-1 8 10-12h-7z',
  food: 'M3 21 18 6M6 18q-5-2-3-8 5 2 3 8 6-2 8 3-6 2-8-3ZM11 13q-5-2-3-8 5 2 3 8 6-2 8 3-6 2-8-3ZM15 9q0-7 7-7 0 7-7 7Z',
  transport: 'M5 4q7-3 14 0v13H5zM5 11h14M8 14h1m6 0h1M9 17l-4 5m10-5 4 5M8 20h8',
  terminals: 'M12 7a2.5 2.5 0 1 0 0-5 2.5 2.5 0 1 0 0 5Zm0 0v15M7 10h10M2 14q2 8 10 8t10-8M2 18v-4l4 2m12 0 4-2v4',
  tourism: 'M4 7h16q2 0 2 2v10H2V9q0-2 2-2ZM9 7V4h6v3m-8 0v12M17 7v12',
  star: 'm12 2 3 6.4 7 1-5 5 1.2 7L12 18l-6.2 3.4 1.2-7-5-5 7-1Z',
  history: 'M3 4v5h5M3 9a9.3 9.3 0 1 1 .5 7M12 7v5l3 2',
  size: 'M3 8V3h5m8 0h5v5M3 16v5h5m8 0h5v-5M4 12h16M7 9l-3 3 3 3m10-6 3 3-3 3',
  link: 'M9 15l6-6m-5-3 2-2a5.66 5.66 0 0 1 8 8l-3 3a5.64 5.64 0 0 1-7 1M14 18l-2 2a5.66 5.66 0 1 1-8-8l3-3a5.64 5.64 0 0 1 7-1',
  locate: 'M20 12a8 8 0 1 1-16 0 8 8 0 1 1 16 0ZM12 2v4m0 12v4M2 12h4m12 0h4M14.5 12a2.5 2.5 0 1 1-5 0 2.5 2.5 0 1 1 5 0Z',
  population: 'M15 8a4 4 0 1 1-8 0 4 4 0 1 1 8 0ZM3 21v-1q0-5 8-5t8 5v1M18 5q5 3 0 6m2 5q2 1 2 4',
  perCapita: 'M3 8h18v12H3zM3 8V6l14-3v5m4 5h-6v3h6',
  employment: 'M3 7h18v13H3zM9 7V4h6v3M3 11q9 5 18 0m-9 1v3',
  satisfaction: 'M22 12a10 10 0 1 1-20 0 10 10 0 1 1 20 0ZM8 14q4 5 8 0M9 9h.1m5.8 0h.1',
}
export type TerritoryIconName = keyof typeof paths
</script>

<script setup lang="ts">
defineProps<{ name: TerritoryIconName }>()
</script>

<template>
  <svg class="territory-icon" aria-hidden="true" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round">
    <path :d="paths[name]" />
  </svg>
</template>
