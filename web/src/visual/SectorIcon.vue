<script setup lang="ts">
defineProps<{ name:string }>()
const paths:Record<string,string>={
 Agriculture:'M4 20L19 5M8 16q-5 0-5-7 6 1 5 7m4-4q-5 0-5-7 6 1 5 7M8 16q6-1 7 4-6 2-7-4M14 10q5-2 7 3-5 1-7-3',
 Energy:'M13 2L5 13h6l-1 9 9-13h-7z',
 Mining:'M5 4q10-2 15 10l-6-4-10 11-2-2L12 8z',
 Metals:'M2 19h9l-2-5H4zM13 19h9l-2-5h-5zM7 12h10l-2-6H9z',
 Chemicals:'M9 3h6m-5 1v6L3 21h18L14 10V4M7 15h10m-5 3h1',
 Machinery:'M12 5a7 7 0 1 0 .1 0M12 9a3 3 0 1 0 .1 0M12 2v3m0 14v3M2 12h3m14 0h3M5 5l2 2m10 10 2 2M5 19l2-2M17 7l2-2',
 Vehicles:'M3 10h18v7H3zM4 10l3-6h10l3 6M5 17v3m14-3v3M6 13h2m8 0h2',
 Electronics:'M5 5h14v14H5zM9 9h6v6H9zM8 2v3m8-3v3M8 19v3m8-3v3M2 8h3m-3 8h3M19 8h3m-3 8h3',
 Construction:'M5 21V3l14 3H2m13 1v6h4v-3M2 21h7',
 Transport:'M5 3h14v13H5zM5 11h14M8 16l-4 5m12-5 4 5M7 19h10',
 Finance:'M2 9l10-6 10 6zM5 12v6m7-6v6m7-6v6M3 21h18',
 Tourism:'M3 8h18v12H3zM8 8V4h8v4M7 8v12M17 8v12',
 'IT and communications':'M4 8q8-8 16 0M7 12q5-5 10 0M10 16q2-2 4 0M12 19v1',
 Textiles:'M8 3l-6 4 3 5 2-2v11h10V10l2 2 3-5-6-4q-4 6-8 0z',
 Coal:'M2 16l5-8 7 1 4-5 4 12-5 4H5zM7 8l5 8 2-7m-2 7 5 4',
 Gas:'M12 2c1 6-7 8-7 13a7 7 0 0 0 14 0c0-4-2-8-7-13zm0 10q-6 7 0 10 6-3 0-10z',
 Renewables:'M4 20L16 8m-9 9C-1 6 14 5 21 3q0 20-14 14z',
 Nuclear:'M4 21q5-9 3-18h10q-2 9 3 18zM7 7h10M6 16h12',
 Wind:'M12 11v11m0-11L10 2l2 1zM12 11l9 2-1 2zM12 11l-8 6v-2z',
 Solar:'M6 6h12l4 12H2zM12 6v15M4 12h16M8 21h8',
 Hydro:'M4 3v11l10-2V3H4M2 17q2-2 5 0t5 0 5 0 5 0M2 21q2-2 5 0t5 0 5 0 5 0',
 Oil:'M12 2Q5 11 5 15a7 7 0 0 0 14 0Q19 11 12 2zM9 15q0 3 3 3',
}
</script>
<template>
  <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linejoin="round" stroke-linecap="round" aria-hidden="true" style="flex:none">
    <path :d="paths[name]??'M2 21V10l6 4v-4l6 4V3h5l3 18zM6 17h1m3 0h1m4 0h1'" />
  </svg>
</template>
