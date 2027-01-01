<script setup lang="ts">
import { computed } from 'vue'
import type { FreightView } from './api'
import { numberFormat, periodLabel } from './format'
import { passageCargo, passageName } from './passage-name'
import { shortMoney } from './money'
import { tx } from './states/catalog'
import { nationalOption } from './states/national'

const props = defineProps<{
  channel: NonNullable<FreightView['passages'][number]['channel']>
  country: (id: string) => string
  focus?: string | null
}>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 }).format
const n = numberFormat({ maximumFractionDigits: 1 }).format
const money = (usd: number) => shortMoney(usd, 'USD')
const labels: Record<string, [string, string]> = {
  open: ['Open', 'Volný průjezd'], restricted: ['Selective ban', 'Selektivní zákaz'], closure: ['Closure', 'Uzávěra'],
  ice: ['Ice', 'Zalednění'], drought: ['Low water', 'Nízký stav vody'], blockade: ['Blockade', 'Blokáda'],
  accident: ['Incident', 'Nehoda'], mines: ['Mines', 'Miny'], repairs: ['Repairs', 'Opravy'],
  convoy: ['Escorts', 'Doprovod'], neutralCanal: ['Neutral transit', 'Neutrální průjezd'],
  locks: ['Lock canal', 'Zdymadlový průplav'], transit: ['Transit passage', 'Tranzitní průjezd'],
  polar: ['Seasonal route', 'Sezónní plavba'], canal: ['Canal', 'Průplav'],
  convention: ['Montreux Convention', 'Úmluva z Montreux'],
}
const label = (id: string) => labels[id] ? tx(...labels[id]) : id
const local = computed(() => props.channel.exposure.find(e => e.country === props.focus))
const history = computed(() => [...props.channel.history].reverse())
</script>

<template>
  <div class="channel">
    <strong>{{ label(channel.status) }}</strong> · {{ label(channel.regime) }}
    <p v-if="history[0]">{{ tx('Cargo booked', 'Rezervovaný náklad') }} · <b>{{ passageCargo(history[0].used) }}</b></p>
    <p>{{ channel.shores.map(country).join(' · ') }}</p>
    <p v-if="channel.operator && (channel.policy !== 'automatic' || channel.fee)">
      {{ country(channel.operator) }} · {{ nationalOption(channel.policy) }}
      <template v-if="channel.target"> · {{ country(channel.target) }}</template>
    </p>
    <p v-if="local" :class="{warn:local.share >= .5}">
      {{ country(local.country) }} · {{ percent(local.share) }} {{ tx('of maritime trade', 'námořního obchodu') }}
    </p>
    <details>
      <summary>{{ tx('Access and capacity', 'Průjezd a kapacita') }}</summary>
      <p>{{ tx('Draft / beam', 'Ponor / šířka') }} · {{ n(channel.draft) }} / {{ n(channel.beam) }} m</p>
      <p v-if="channel.fee">{{ tx('Toll / receipts', 'Mýtné / výnos') }} · {{ percent(channel.fee / 10) }} · {{ money(history[0]?.feesUsd ?? 0) }}</p>
      <p v-if="channel.improvement">{{ tx('Expansion', 'Rozšíření') }} · +{{ percent(channel.improvement) }}</p>
      <p v-if="channel.regime === 'locks'">{{ tx('Reservoir / use', 'Zásoba vody / spotřeba') }} · {{ percent(channel.water) }} / {{ n(channel.waterUsed) }} mil. m³</p>
      <p v-if="channel.navalBans.length">{{ tx('Naval ban', 'Zákaz pro válečné lodě') }} · {{ channel.navalBans.map(country).join(', ') }}</p>
      <p v-if="channel.tradeBans.length">{{ tx('Trade ban', 'Zákaz pro obchodní lodě') }} · {{ channel.tradeBans.map(country).join(', ') }}</p>
      <p v-if="channel.damage">{{ tx('Damage', 'Poškození') }} · {{ percent(channel.damage) }}</p>
      <p v-if="channel.blockade || channel.mines || channel.escort">
        {{ tx('Blockade / mines / escorts', 'Blokáda / miny / doprovod') }} ·
        {{ [channel.blockade, channel.mines, channel.escort].map(percent).join(' / ') }}
      </p>
    </details>
    <details v-if="channel.detours?.length">
      <summary>{{ tx('Main detours this month', 'Hlavní objížďky tento měsíc') }}</summary>
      <p v-for="d in channel.detours" :key="d.via.join('/')">
        <b>{{ money(d.cargoUsd) }}</b> · {{ d.via.map(passageName).join(' → ') }}
      </p>
    </details>
    <details v-if="channel.exposure.length">
      <summary>{{ tx('Share of maritime trade by country', 'Podíl námořního obchodu podle zemí') }}</summary>
      <div v-for="e in channel.exposure" :key="e.country" class="entry">
        <span>{{ country(e.country) }}</span><span>{{ money(e.cargoUsd) }}</span><b :class="{warn:e.share>=.5}">{{ percent(e.share) }}</b>
      </div>
    </details>
    <details>
      <summary>{{ tx('History · cargo, capacity lost & tolls', 'Historie · náklad, ztráta kapacity a mýtné') }}</summary>
      <div v-for="row in history" :key="row.month" class="entry">
        <span>{{ periodLabel(row.month) }} · {{ label(row.status) }}<br>{{ passageCargo(row.used) }}</span><span>{{ percent(row.loss) }}</span><b>{{ money(row.feesUsd) }}</b>
      </div>
    </details>
  </div>
</template>

<style scoped>
.channel {font-size:12px;line-height:1.45;font-variant-numeric:tabular-nums;margin:4px 0 8px}
.channel summary {cursor:pointer;padding:6px 0;border-top:1px solid var(--line);font-weight:600}
.entry {display:grid;grid-template-columns:1fr auto auto;gap:8px;align-items:baseline;padding:4px 0}
.warn {color:var(--danger,#b45309)}
</style>
