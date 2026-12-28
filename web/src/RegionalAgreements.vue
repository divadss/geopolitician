<script setup lang="ts">
import type { RegionalAgreement } from './api'
import { numberFormat } from './format'
import { t } from './observer/locale'

const props = defineProps<{ items: RegionalAgreement[]; country: string; location: (id: string) => string }>()
defineEmits<{ map: [] }>()
const percent = numberFormat({ style: 'percent', maximumFractionDigits: 1 })
const integer = numberFormat({ maximumFractionDigits: 0 })
const motions: Record<string, string> = {
  Founding: 'New trade agreement', Accession: 'Application for membership',
  Reduction: 'Deeper tariff cuts', Mobility: 'Labour mobility',
}
const stages: Record<string, string> = {
  Consultation: 'In trade talks', Ratification: 'Awaiting ratification',
  Accepted: 'Ratified', Declined: 'Talks closed without agreement',
}
function pending(row: RegionalAgreement) {
  return ['Consultation', 'Ratification'].includes(row.sessions[0]?.stage ?? '')
}
function status(row: RegionalAgreement) {
  const discussion = row.sessions[0]
  if (row.dissolved) return t('Dissolved')
  if (row.suspended.includes(props.country)) return t('Rights suspended')
  if (pending(row) && discussion) return t(stages[discussion.stage]!)
  if (row.member) return t('Current members') + ' · ' + row.members.length
  if (row.former) return t('Former member')
  return t('Talks closed without agreement')
}
</script>

<template>
  <section class="regional-trade" :aria-label="t('Trade and defense partners')">
    <div class="heading">
      <h3 v-if="items.length">Regional trade agreements</h3>
      <button type="button" class="overview-link" @click="$emit('map')">Show partners on map</button>
    </div>
    <details v-for="row in items" :key="row.id" :open="pending(row)">
      <summary><strong>{{ row.name }}</strong> · {{ status(row) }}</summary>
      <p v-if="row.dissolved"><span>Dissolved on</span> {{ t(row.dissolved) }}</p>
      <template v-if="row.members.length">
        <p>{{ row.members.map(location).join(' · ') }}</p>
        <p><span>Bloc cohesion</span> <b>{{ integer.format(row.cohesion) }} / 100</b></p>
      </template>
      <p v-if="row.suspended.length"><span>Rights suspended</span> · {{ row.suspended.map(location).join(', ') }}</p>
      <dl v-if="row.terms && !row.dissolved">
        <div><dt>Effective from</dt><dd>{{ t(row.terms.effective) }}</dd></div>
        <div><dt>Industrial tariff reduction</dt><dd>{{ percent.format(row.terms.industrialRelief) }}</dd></div>
        <div><dt>Primary goods tariff reduction</dt><dd>{{ percent.format(row.terms.primaryRelief) }}</dd></div>
        <div v-if="row.terms.labourAccess"><dt>Labour mobility</dt><dd>In effect</dd></div>
      </dl>
      <article v-for="session in row.sessions" :key="session.opened">
        <div class="heading">
          <b>{{ t(motions[session.motion] ?? session.motion) }}</b>
          <time :datetime="session.reviewed">{{ t(session.reviewed) }}</time>
        </div>
        <p><span>Proposed by</span> {{ location(session.sponsor) }} · {{ t(stages[session.stage] ?? session.stage) }}</p>
        <p v-if="session.reason">{{ t(session.reason) }}</p>
        <details v-if="session.votes?.length" class="votes">
          <summary>
            <span>{{ session.votes.some(v => v.seats) ? t('Ratification votes') : t('Government positions') }}</span>
            · {{ session.votes.filter(v => v.approved).length }} / {{ session.votes.length }}
          </summary>
          <dl>
            <div v-for="vote in session.votes" :key="vote.country">
              <dt>{{ location(vote.country) }}</dt>
              <dd>
                {{ vote.approved ? t('Approval') : t('No consent') }}
                <span v-if="vote.seats"> · {{ vote.votes }} / {{ vote.seats }}</span>
              </dd>
            </div>
          </dl>
        </details>
        <p v-else>{{ session.parties.map(location).join(' · ') }}</p>
      </article>
    </details>
  </section>
</template>

<style scoped>
.regional-trade { overflow-wrap: anywhere; font-variant-numeric: tabular-nums }
.heading { display: flex; flex-wrap: wrap; align-items: baseline; justify-content: space-between; gap: .25rem .6rem }
.heading h3 { margin-bottom: .2rem }
.regional-trade button { max-width: 100%; white-space: normal }
.regional-trade > details { border-bottom: 1px solid var(--line); padding: .3rem 0 }
.regional-trade summary { padding: .3rem 0 }
.regional-trade article { border-inline-start: 2px solid var(--line); padding-inline-start: .65rem; margin-block: .6rem }
.regional-trade p, .regional-trade article, .regional-trade dl { font-size: .84rem; line-height: 1.4 }
.regional-trade p { margin-block: .25rem }
.regional-trade dl { margin-block: .4rem }
.votes summary { font-weight: 600 }
</style>
