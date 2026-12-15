<script setup lang="ts">
import type { EquipmentCategory, EquipmentType } from './api'

defineProps<{ category: EquipmentCategory | 'AirDefense'; model: string | null; type?: EquipmentType | null }>()
</script>

<template>
  <svg viewBox="0 0 32 24" fill="currentColor" aria-hidden="true">
    <path
      v-if="category === 'Tanks' && model === 'Cairn A1'"
      d="M2 14h25l3 2-4 4H6Zm7-1 2-5h7l1 2h10v2H19l-1 1Z"
    />
    <path
      v-else-if="category === 'Tanks' && model === 'Rook M2'"
      d="M2 13h26l2 4-3 3H5l-3-3Zm6-1 2-5 7-1 4 2h9v2H21l-2 2Z"
    />
    <path
      v-else-if="category === 'Tanks' && model === 'Bastion C3'"
      d="M1 14h28l2 3-4 3H5l-4-3Zm4-1 4-5h4l2-3h5l4 4h7v2h-7l-4 2Z"
    />
    <g v-else-if="category === 'Tanks'">
      <path d="M3 12h24l3 3-3 5H6l-4-4Zm6-1 2-5h8l2 2h10v2H20l-1 1Z" />
      <path d="M8 16h1m4 0h1m4 0h1m4 0h1" fill="none" stroke="#29444a" stroke-width="1.7" stroke-linecap="round" />
    </g>
    <path v-else-if="category === 'Artillery'" d="M16 2 3 8l13 6 13-6ZM3 12l13 6 13-6v3l-13 6-13-6Z" />
    <g v-else-if="category === 'ArmoredVehicles'">
      <path d="M2 14l3-4h5l2-4h8l4 4h3l3 4v3H2Zm13-5h4V7h-4Z" fill-rule="evenodd" />
      <circle cx="7" cy="18" r="3" />
      <circle cx="16" cy="18" r="3" />
      <circle cx="25" cy="18" r="3" />
    </g>
    <path
      v-else-if="category === 'Aircraft'"
      d="M16 1c1.4 2.2 2.1 4.5 2.1 7.3v1.3L29 16v2l-11-3v3.5l4 2.3v1.5l-6-1-6 1v-1.5l4-2.3V15L3 18v-2l10.9-6.4V8.3C13.9 5.5 14.6 3.2 16 1Z"
    />
    <g v-else-if="category === 'SurfaceShips' && type === 'PatrolAndSupportShips'">
      <path d="M2 14h18l10-3-6 8H6ZM6 13l2-6h8l4 6h-3l-2-4h-2v4h-2V9H9l-1 4Z" />
      <path d="M10 7V3h1v4ZM4 21h20v1H4Z" />
    </g>
    <g v-else-if="category === 'SurfaceShips'">
      <path d="M2 15h23l6-3-5 8H7Z" />
      <path d="M8 14v-3h4V8h4V3h2v5h3v3h4v3Z" />
    </g>
    <g v-else-if="category === 'AircraftCarriers'">
      <path d="M1 11h30v2l-6 7H7l-6-6Zm18-1V6h3V3h2v3h3v4Z" />
      <path d="M5 13h20" fill="none" stroke="#29444a" stroke-width="1.4" stroke-dasharray="3 2" />
    </g>
    <g v-else-if="category === 'AirDefense'">
      <path d="M1 15h30v4H1zM7 14l5-6 2 2-3 4Zm6 0 6-7 2 2-4 5ZM12 3l2 2-8 9-2-2Zm7-1 2 2-9 10-2-2Z" />
      <circle cx="7" cy="19" r="2.5" /><circle cx="16" cy="19" r="2.5" /><circle cx="25" cy="19" r="2.5" />
    </g>
    <g v-else-if="category === 'Submarines'">
      <path d="M4 13c4-3 18-3 24 0 4 2 4 4 0 6-6 3-20 3-24 0l-2 2H1v-9h1Zm8-3 2-4h3V3h4v2h-2v1h2l2 4Z" />
    </g>
  </svg>
</template>
