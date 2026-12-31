<script setup lang="ts">
import { computed } from 'vue'
import type { MissileLedger } from './api'
import { copy } from './folio'
import { dateFormat, numberFormat } from './format'

const props = defineProps<{ ledger: MissileLedger; location: (id: string) => string }>()
const names = computed(() => ({
  AirDefense: copy('Air defence', 'Protiletadlové'),
  AirToAir: copy('Air-to-air', 'Vzduch–vzduch'),
  AirToGround: copy('Air-to-ground', 'Vzduch–země'),
  AntiShip: copy('Anti-ship', 'Protilodní'),
  Cruise: copy('Cruise', 'S plochou dráhou letu'),
  Ballistic: copy('Ballistic', 'Balistické'),
  AntiTank: copy('Anti-tank', 'Protitankové'),
}))
const modes = computed(() => ({
  Domestic: copy('Domestic production', 'Domácí výroba'),
  License: copy('Licensed production', 'Licenční výroba'),
  Import: copy('Import', 'Dovoz'),
}))
const number = numberFormat({ maximumFractionDigits: 0 })
const month = dateFormat({ month: 'long', year: 'numeric', timeZone: 'UTC' })
const total = computed(() => props.ledger.stocks.reduce((n, m) => n + m.quantity, 0))
</script>

<template>
  <details class="missile-book">
    <summary>{{ copy('Conventional missiles', 'Konvenční střely') }} · {{ number.format(total) }} {{ copy('in stock','skladem') }}</summary>
    <p>{{ copy('Current stock and cumulative flows since', 'Aktuální zásoba a součet změn od') }} {{ month.format(new Date(ledger.since)) }}.</p>
    <div class="columns headings">
      <span>{{ copy('Category', 'Kategorie') }}</span><span>{{ copy('Stock', 'Sklad') }}</span>
      <span>{{ copy('Made', 'Výroba') }}</span><span>{{ copy('Fired', 'Použito') }}</span>
    </div>
    <details v-for="row in ledger.stocks" :key="row.kind" class="bin">
      <summary class="columns">
        <span>{{ names[row.kind] }}</span>
        <b :class="{ empty: !row.quantity && (row.used || row.shortfall) }">{{ number.format(row.quantity) }}</b>
        <span>{{ number.format(row.made) }}</span>
        <span>{{ number.format(row.used) }}</span>
      </summary>
      <div class="inner">
        <dl>
          <div><dt>{{ copy('Opening stock', 'Počáteční zásoba') }}</dt><dd>{{ number.format(row.opening) }}</dd></div>
          <div v-if="row.quantity"><dt>{{ copy('Next batch grade', 'Úroveň vydávané série') }}</dt><dd>{{ row.grade }}/100</dd></div>
          <div><dt>{{ copy('Of which licensed', 'Z výroby v licenci') }}</dt><dd>{{ number.format(row.licensed) }}</dd></div>
          <div><dt>{{ copy('Imported', 'Dovezeno') }}</dt><dd>{{ number.format(row.imported) }}</dd></div>
          <div><dt>{{ copy('Exported', 'Vyvezeno') }}</dt><dd>{{ number.format(row.exported) }}</dd></div>
          <div><dt>{{ copy('Expired', 'Vyřazeno pro stáří') }}</dt><dd>{{ number.format(row.expired) }}</dd></div>
          <div v-if="row.netTransfers"><dt>{{ copy('Territorial transfers', 'Územní převody') }}</dt><dd>{{ number.format(row.netTransfers) }}</dd></div>
          <div v-if="row.lostInTransit"><dt>{{ copy('Lost in transit', 'Odepsáno při dopravě') }}</dt><dd>{{ number.format(row.lostInTransit) }}</dd></div>
          <div v-if="row.shortfall"><dt>{{ copy('Unfilled requests', 'Nevykryté požadavky v kusech') }}</dt><dd>{{ number.format(row.shortfall) }}</dd></div>
        </dl>
        <p v-if="row.order">
          {{ modes[row.order.mode] }} · {{ location(row.order.plant) }} · {{ location(row.order.supplier) }}<br>
          {{ copy('Remaining', 'Zbývá vyrobit') }} {{ number.format(row.order.remaining) }}
          <strong v-if="row.order.held"> · {{ copy('Paused', 'Pozastaveno') }}</strong>
        </p>
        <p v-if="row.incoming">
          {{ copy('In transit', 'Na cestě') }} · {{ number.format(row.incoming.quantity) }} · {{ location(row.incoming.supplier) }}
        </p>
      </div>
    </details>
  </details>
</template>

<style scoped>
.missile-book { font-variant-numeric:tabular-nums; container-type:inline-size }
.missile-book p { margin:6px 0 10px; font-size:var(--caption); color:var(--muted) }
.columns { display:grid; grid-template-columns:minmax(0,1.8fr) repeat(3,minmax(0,1fr)); gap:4px; align-items:center; text-align:end; font-size:var(--caption) }
.columns > :first-child { text-align:start; overflow-wrap:anywhere }
.headings { color:var(--muted); padding-block:6px }
.bin { border-top:1px solid var(--line); padding:0; margin:0 }
.bin > summary { cursor:pointer; padding:9px 0; list-style:none }
.bin > summary::after { display:none }
.bin > summary > span:first-child::before { content:'▸ '; color:var(--muted) }
.bin[open] > summary > span:first-child::before { content:'▾ ' }
.bin[open] > summary b { color:var(--mint) }
.bin .empty { color:var(--danger, #dc875a) }
.inner { border-inline-start:2px solid var(--mint); padding-inline:10px; margin-bottom:10px; overflow-wrap:anywhere }
.inner dl { display:grid; grid-template-columns:repeat(auto-fit,minmax(min(158px,100%),1fr)); gap:5px 16px; font-size:var(--caption) }
.inner dl div { display:flex; flex-wrap:wrap; gap:4px; justify-content:space-between }
.inner dd { margin:0 }
@container (max-width:320px) { .columns { font-size:11px; grid-template-columns:minmax(0,1.6fr) repeat(3,minmax(0,1fr)) } }
</style>
