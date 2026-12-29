<script setup lang="ts">
import { computed } from 'vue'
import { t } from '../observer/locale'
import { amount, dated, place } from './catalog'
import { explain } from './messages'
import type { Story } from './model'

const props = defineProps<{ story: Story; preparing?: boolean }>()
const reactions = computed(() => {
  const { local, garrison, trade, withdrawal } = props.story
  const responses = [
    { title: 'Local response', entry: local },
    { title: 'Garrison', entry: garrison },
    { title: 'Trade and transit', entry: trade },
  ].flatMap(({ title, entry }) => entry ? [{ ...entry, title }] : [])
  const entries = withdrawal ? [...responses, { ...withdrawal, title: 'Withdrawal before independence' }] : responses
  return entries.sort((a, b) => a.on.localeCompare(b.on))
})
</script>

<template>
  <section class="founding-history">
    <h4>Road to independence</h4>
    <p v-if="story.appointment">{{ explain(story.appointment) }}</p>
    <ol>
      <li v-for="r in reactions" :key="r.title">
        <time :datetime="r.on">{{ dated(r.on) }}</time>
        <div>
          <b>{{ t(r.title) }}</b>
          <div v-if="'dispatched' in r" data-testid="withdrawal-history">
            <p v-if="r.dispatched">{{ 'Warheads dispatched' }} · {{ amount(r.dispatched) }}</p>
            <p v-if="r.diverted">{{ 'Incoming warheads diverted' }} · {{ amount(r.diverted) }}</p>
            <small>The warheads remain under the control of the parent state.</small>
          </div>
          <template v-else>
            <span v-if="r.party"> · {{ r.party }}</span>
            <span v-if="r.country"> · {{ place(r.country) }}</span>
            <p>{{ explain(r.text) }}</p>
            <small v-if="r.capital && !preparing" :class="r.capital > 0 ? 'state-positive' : 'state-negative'">
              {{ t('Political capital') }} {{ r.capital > 0 ? '+' : '' }}{{ r.capital }}
            </small>
          </template>
        </div>
      </li>
    </ol>
  </section>
</template>

<style scoped>
.founding-history ol { margin: 0; padding: 0; list-style: none }
.founding-history li { display: flex; flex-wrap: wrap; gap: 3px 14px; padding-block: 9px; border-top: 1px solid var(--line) }
.founding-history time { min-width: 90px; font-size: .82rem; font-variant-numeric: tabular-nums }
.founding-history li > div { flex: 1 1 240px; min-width: 0; overflow-wrap: anywhere }
.founding-history p { margin: 3px 0 }
</style>
