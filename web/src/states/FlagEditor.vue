<script setup lang="ts">
import { t } from '../observer/locale'
import StateFlag from './StateFlag.vue'
import { patterns, type Flag } from './flags'
const flag = defineModel<Flag>({ required: true })
const labels = ['Horizontal bands', 'Vertical bands', 'Wedge', 'Cross', 'Diagonal', 'Disc']
const colours = ['first', 'second', 'third'] as const
const titles = ['First colour', 'Second colour', 'Third colour']
</script>

<template>
  <div class="state-emblem">
    <StateFlag :flag="flag" />
    <div>
      <div class="flag-schemes" role="group" aria-label="Flag pattern">
        <button
          v-for="(pattern, i) in patterns" :key="pattern" type="button" :title="t(labels[i]!)"
          :aria-label="t(labels[i]!)" :aria-pressed="flag.pattern === pattern" @click="flag.pattern = pattern"
        ><StateFlag :flag="{ ...flag, pattern }" /></button>
      </div>
      <div class="flag-colours">
        <label v-for="(key, i) in colours" :key="key">
          <input type="color" :aria-label="t(titles[i]!)" :value="'#' + flag[key]" @input="flag[key] = ($event.target as HTMLInputElement).value.slice(1).toUpperCase()">
          <code>{{ flag[key] }}</code>
        </label>
      </div>
    </div>
  </div>
  <small>Use three distinct colours. Existing flags and reserved symbols are checked before payment.</small>
</template>
