<script setup lang="ts">
import type { SecurityProfile } from './api'
import { numberFormat } from './format'
import { localCountry, localPlace } from './observer/place-names'

defineProps<{ civil: NonNullable<SecurityProfile['civilConflicts']>[number] }>()
const score = numberFormat({ maximumFractionDigits: 1 })
const share = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
</script>

<template>
  <section class="civil" aria-label="Regional civil authority">
    <h3><span>Regional civil authority</span> · {{ localCountry(civil.country) }}</h3>
    <p><strong>{{ civil.phase }}</strong> · <time>{{ civil.asOf }}</time></p>
    <p v-if="civil.transferOn"><span>Transfer of government</span> · {{ civil.transferOn }}</p>
    <p v-if="civil.restorationOn"><span>Former ruling movement returns</span> · {{ civil.restorationOn }}</p>
    <dl>
      <div><dt>Intervention objective</dt><dd>{{ civil.objective }}</dd></div>
      <div><dt>Domestic opposition</dt><dd>{{ civil.opposition }}</dd></div>
      <div><dt>Government viability</dt><dd>{{ score.format(civil.viability) }} / 100</dd></div>
      <div><dt>International recognition</dt><dd>{{ score.format(civil.recognition) }} / 100</dd></div>
    </dl>
    <details :open="civil.regions.length === 1">
      <summary><span>Local control</span> · {{ civil.regions.length }}</summary>
      <small>Estimated shares of civil authority. Sovereignty is recorded separately.</small>
      <div class="key"><span>Government</span><span>Domestic opposition</span><span>Foreign administration</span></div>
      <div class="areas">
        <details v-for="r in civil.regions" :key="r.regionId" :open="civil.regions.length === 1">
          <summary>
            {{ localPlace(r.region) }}
            <span class="bar" aria-hidden="true">
              <i :style="{ width: r.government + '%' }" /><i :style="{ width: r.opposition + '%' }" /><i :style="{ width: r.foreign + '%' }" />
            </span>
            <span class="shares">{{ share.format(r.government / 100) }} · {{ share.format(r.opposition / 100) }} · {{ share.format(r.foreign / 100) }}</span>
          </summary>
          <dl>
            <div><dt>Government support</dt><dd>{{ share.format(r.support / 100) }}</dd></div>
            <div><dt>Administration</dt><dd>{{ score.format(r.administration) }} / 100</dd></div>
            <div><dt>Public safety</dt><dd>{{ score.format(r.safety) }} / 100</dd></div>
            <div><dt>Infrastructure</dt><dd>{{ score.format(r.infrastructure) }} / 100</dd></div>
            <div><dt>Intensity</dt><dd>{{ score.format(r.intensity) }} / 100</dd></div>
          </dl>
        </details>
      </div>
    </details>
  </section>
</template>

<style scoped>
.civil { padding: .8rem; margin-block: 1rem; border: 1px solid var(--line); border-radius: 8px; background: var(--raised); }
h3, p { margin: 0 0 .45rem; }
.key { display: flex; flex-wrap: wrap; gap: .45rem 1rem; font-size: .8rem; margin-block: .6rem; }
.key span::before { content: ''; display: inline-block; width: .65rem; height: .65rem; margin-right: .25rem; border-radius: 2px; }
.key span:first-child::before, i:first-child { background: #45bba3; }
.key span:nth-child(2)::before, i:nth-child(2) { background: #bf87ff; }
.key span:last-child::before, i:last-child { background: #eda951; }
.areas { max-height: 23rem; overflow: auto; }
.areas details { border-top: 1px solid var(--line); padding-block: .45rem; }
summary { cursor: pointer; }
.bar { display: flex; overflow: hidden; border-radius: 3px; height: .42rem; margin-block: .3rem; }
.shares { font-variant-numeric: tabular-nums; font-size: .85rem; }
</style>
