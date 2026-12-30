<script setup lang="ts">
import { computed } from 'vue'
import { tx } from './catalog'
import { peaceLabel } from './actions'
import type { PeaceMode } from './model'

const mode = defineModel<PeaceMode>({ required: true })
defineProps<{ current?: PeaceMode | null; territorial?: boolean }>()
const modes: PeaceMode[] = ['automatic', 'manual', 'objective', 'urgent']
const help = computed(() => {
  switch (mode.value) {
    case 'manual': return tx('To seek peace later, open Peace talks and choose As soon as possible. Surrender or loss of authority can still end the war.',
      'Až budete chtít uzavřít mír, v mírových jednáních zvolte „Co nejrychleji“. Kapitulace nebo ztráta pravomoci může válku ukončit i dřív.')
    case 'objective': return tx('Peace talks start when the main objective is complete. The other side must agree.',
      'Vláda nabídne mír po splnění hlavního cíle. Protistrana musí souhlasit.')
    case 'urgent': return tx('Offer peace now, even without gains. The other side may refuse or demand compensation.',
      'Vláda nabídne mír i bez dosažení cíle. Protistrana může odmítnout nebo požadovat reparace.')
    default: return tx('The government weighs progress, losses and public support.',
      'Vláda zváží postup vojsk, ztráty a podporu veřejnosti.')
  }
})
</script>

<template>
  <label>{{ tx('When to seek peace', 'Ukončení války') }}
    <select v-model="mode" data-testid="peace-mode" required>
      <option v-for="item in modes" :key="item" :value="item" :disabled="item === current">
        {{ peaceLabel(item) }}{{ item === current ? tx(' (current)', ' (platí)') : '' }}
      </option>
    </select>
  </label>
  <small aria-live="polite">{{ mode === 'objective' && territorial ?
    tx('Offer peace once the region is under military control. The other side must agree to a border change.',
       'Vláda nabídne mír po obsazení kraje. Změnu hranic musí protistrana odsouhlasit.') : help }}</small>
</template>
