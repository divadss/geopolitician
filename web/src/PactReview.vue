<script setup lang="ts">
import type { DefensePact } from './api'
import { t } from './observer/locale'

defineProps<{ review: NonNullable<DefensePact['review']>; location: (id: string) => string }>()
</script>

<template>
  <div class="pact-review">
    <article v-for="item in review.suspensions" :key="item.country">
      <strong>{{ location(item.country) }} · <span>Cooperation suspended</span></strong>
      <p>{{ t(item.since) }} · <span>Attack on an ally</span> · {{ location(item.defender) }}</p>
      <p v-if="item.quietSince"><span>Fighting stopped</span> · {{ t(item.quietSince) }}</p>
    </article>
    <article v-for="notice in review.notices" :key="notice.country">
      <strong>{{ location(notice.country) }} · <span>Withdrawal announced</span></strong>
      <p>{{ t(notice.on) }} · <span>Notice period in months</span> · {{ notice.months }}</p>
      <p>Membership continues during the notice period.</p>
    </article>
    <details
      v-for="a in review.applications" :key="a.opened + a.applicant"
      :open="a.stage === 'Invited'"
    >
      <summary>
        <span>{{ location(a.applicant) }}</span> · {{ t(a.stage === 'Invited' ? 'Awaiting ratification' :
          a.stage === 'Accepted' ? 'Ratified' : 'Not admitted') }}
      </summary>
      <p><span>Invitation</span> · {{ t(a.opened) }}</p>
      <p v-if="a.reason">{{ t(a.reviewed) }} · {{ t(a.reason) }}</p>
      <dl v-if="a.votes?.length">
        <div v-for="vote in a.votes" :key="vote.country">
          <dt>{{ location(vote.country) }}</dt>
          <dd>{{ t(vote.approved ? 'Approval' : 'No consent') }}<span v-if="vote.seats"> · {{ vote.votes }} / {{ vote.seats }}</span></dd>
        </div>
      </dl>
    </details>
  </div>
</template>

<style scoped>
.pact-review { overflow-wrap: anywhere; font-variant-numeric: tabular-nums }
.pact-review article { border-inline-start: 2px solid var(--danger); padding-inline-start: .65rem; margin-block: .6rem }
.pact-review p { line-height: 1.4; font-size: .84rem; margin: .25rem 0 }
.pact-review summary { font-weight: 600; padding-block: .25rem }
</style>
