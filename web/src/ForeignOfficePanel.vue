<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { Agreement, ForeignOffice } from './api'
import { dateFormat, numberFormat } from './format'
import { t } from './observer/locale'
import { localTerritory } from './observer/place-names'
import { fold } from './observer/preferences'
import AgreementList from './AgreementList.vue'
import DiplomaticContacts from './DiplomaticContacts.vue'

const props = defineProps<{ office: ForeignOffice }>()
const emit = defineEmits<{ trace: [id: string]; inspect: [partner: string] }>()
const tab = ref<'active' | 'closed' | 'history'>('active')
const score = numberFormat({ maximumFractionDigits: 1 }).format
const credibility = numberFormat({ style: 'percent', maximumFractionDigits: 0 }).format
const day = dateFormat({ dateStyle: 'medium', timeZone: 'UTC' }).format
const active = (file: Agreement) => ['In force', 'Proposal', 'Counteroffer'].includes(file.stage)
const current = computed(() => props.office.agenda.filter(active).sort((a, b) =>
  (b.terms?.delay ?? 0) - (a.terms?.delay ?? 0) || b.updated.localeCompare(a.updated)))
const closed = computed(() => props.office.agenda.filter(f => !active(f)).sort((a, b) => b.updated.localeCompare(a.updated)))
const files = computed(() => tab.value === 'active' ? current.value : closed.value)
const attention = computed(() => current.value.filter(item => item.terms?.delay).length)
const limit = 5
const filter = ref<'all' | 'ours' | 'theirs' | 'late'>('all')
const query = ref('')
const search = computed(() => fold(query.value))
const ours = computed(() => files.value.filter(item => item.requested).length)
const history = computed(() => tab.value === 'history')
const searchable = computed(() => (history.value ? props.office.contacts.length : files.value.length) > limit ||
  !!query.value || filter.value !== 'all')
function matches(partner: string) {
  return !search.value || fold(partner + ' ' + localTerritory(partner)).includes(search.value)
}
const contacts = computed(() => props.office.contacts.filter(c => matches(c.partner)))
const displayed = computed(() => files.value.filter(f => matches(f.partner) &&
  (filter.value === 'all' || (filter.value === 'late' ? !!f.terms?.delay : f.requested === (filter.value === 'ours')))))
const expanded = ref(false)
const count = computed(() => history.value ? contacts.value.length : displayed.value.length)
const end = computed(() => expanded.value ? count.value : limit)
watch(tab, () => { filter.value = 'all'; query.value = '' })
watch([tab, query, filter], () => { expanded.value = false })
</script>

<template>
  <section class="foreign-office" :aria-label="t('Agreements and trust')">
    <div class="standing">
      <strong>{{ t('Commitment record') }}</strong>
      <span>{{ t('Reliability') }} <b>{{ score(office.reliability) }} / 100</b></span>
    </div>
    <p>
      {{ t('Fulfilled commitments') }} {{ office.honoured }} · {{ t('Broken commitments') }} {{ office.reneged }}
      <span v-if="attention" class="attention"> · {{ t('In arrears') }} {{ attention }}</span>
    </p>
    <p v-if="office.reviewedOn">{{ t('Last government review') }} · {{ day(Date.parse(office.reviewedOn)) }}</p>
    <details v-if="office.guarantees?.length" class="guarantees">
      <summary>{{ t('Postwar security guarantees') }} · {{ office.guarantees.length }}</summary>
      <div v-for="pledge in office.guarantees" :key="[pledge.sponsor, pledge.protected, pledge.against].join('/')">
        <p><b>{{ localTerritory(pledge.sponsor) }} → {{ localTerritory(pledge.protected) }}</b> · {{ t('Against') }} {{ localTerritory(pledge.against) }}</p>
        <span>{{ day(Date.parse(pledge.from)) }} – {{ day(Date.parse(pledge.until)) }}</span>
        <p>{{ t('Credibility at signing') }} {{ credibility(pledge.credibility) }} · {{ t('Public assessment') }} <b>{{ credibility(pledge.publicCredibility) }}</b></p>
      </div>
    </details>
    <div class="switch" role="group" :aria-label="t('Diplomatic records')">
      <button type="button" :aria-pressed="tab === 'active'" @click="tab = 'active'">{{ t('Ongoing') }} · {{ current.length }}</button>
      <button type="button" :aria-pressed="tab === 'closed'" @click="tab = 'closed'">{{ t('Closed') }} · {{ closed.length }}</button>
      <button type="button" :aria-pressed="tab === 'history'" @click="tab = 'history'">{{ t('Trust') }} · {{ office.contacts.length }}</button>
    </div>
    <div v-if="searchable" class="filters">
      <select v-if="!history" v-model="filter" :aria-label="t('Filter agreements')">
        <option value="all">{{ t('All talks') }} · {{ files.length }}</option>
        <option value="ours">{{ t('Initiated by us') }} · {{ ours }}</option>
        <option value="theirs">{{ t('Initiated by partner') }} · {{ files.length - ours }}</option>
        <option v-if="tab === 'active' && (attention || filter === 'late')" value="late">{{ t('In arrears') }} · {{ attention }}</option>
      </select>
      <input v-model="query" type="search" :aria-label="t('Find a partner')" :placeholder="t('Find a partner')" @keydown.esc.stop>
    </div>
    <p v-if="!count && searchable" role="status">{{ t('No matching records.') }}</p>
    <template v-else-if="history">
      <p v-if="!office.contacts.length">{{ t('There are no recorded experiences yet.') }}</p>
      <DiplomaticContacts v-else :items="contacts.slice(0, end)" @trace="emit('trace', $event)" />
    </template>
    <template v-else>
      <p v-if="tab === 'closed'">{{ t('Talks concluded in the past six months.') }}</p>
      <AgreementList v-if="displayed.length" :items="displayed.slice(0, end)" @trace="emit('trace', $event)" @inspect="emit('inspect', $event)" />
      <p v-else>{{ t('No agreements in this section.') }}</p>
    </template>
    <button v-if="count > limit" class="more" type="button" :aria-expanded="expanded" @click="expanded = !expanded">
      {{ t(expanded ? 'Show fewer' : 'Show all') }}<template v-if="!expanded"> · {{ count }}</template>
    </button>
  </section>
</template>

<style scoped>
.foreign-office { padding: 12px 0 4px; margin: 0 0 8px; overflow-wrap: anywhere; font-variant-numeric: tabular-nums }
.standing, .switch { display: flex; flex-wrap: wrap; align-items: baseline; gap: 5px 9px; justify-content: space-between }
.standing strong { font: 600 18px var(--serif); color: var(--text) }
.standing span, .foreign-office p { color: var(--muted); font-size: .94em }
.standing b { color: var(--text) }
.foreign-office p { margin: 6px 0 }
.switch { margin-top: 9px; gap: 0; align-items: stretch }
.switch button { border-radius: 0; flex: 1 1 auto; background: transparent; padding: 7px; color: var(--muted); font-size: .96em; border: 0; border-bottom: 2px solid transparent }
.switch button:hover { background: var(--hover) }
.switch button[aria-pressed=true] { border-color: var(--mint); color: var(--mint); font-weight: 600 }
.filters { display: flex; flex-wrap: wrap; gap: 6px; margin-block: 8px }
.filters :is(select,input) { width: auto; min-width: 0; padding: 5px 6px; border: 1px solid var(--line); background: var(--raised); color: var(--text); font: inherit; font-size: .94em }
.filters select { flex: 3 1 152px; text-overflow: ellipsis }
.filters input { flex: 2 1 101px }
.filters input::placeholder { color: var(--muted) }
.attention { color: var(--bad) }
.guarantees { margin-top: 9px }
.guarantees summary { cursor: pointer; font-weight: 600 }
.guarantees div { padding-left: 10px; border-left: 2px solid var(--line); margin-block: 9px }
.guarantees b { color: var(--text) }
.guarantees span { color: var(--muted); font-size: .92em }
.more { width: 100%; padding: 6px; background: transparent; color: var(--mint); font-size: .94em }
</style>
