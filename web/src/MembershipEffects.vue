<script setup lang="ts">
import { computed } from 'vue'
import type { MembershipRow } from './MembershipTable.vue'
import { numberFormat, periodLabel } from './format'
import { compact } from './observer/preferences'

const props = defineProps<{ row: MembershipRow }>()
const org = computed(() => props.row.organization)
const account = computed(() => org.value?.settlement)
const eu = computed(() => props.row.europe)
const score = numberFormat({ maximumFractionDigits: 1 })
const usd = (millions: number) => compact(millions * 1e6) + ' USD'
</script>

<template>
  <div class="membership-effects">
    <strong>{{ row.bodyId ? 'Effect of this decision' : 'What this means for the country' }}</strong>
    <template v-if="eu">
      <p v-if="eu.dissolved">The common budget and joint EU decisions have ended.</p>
      <p v-else-if="eu.member">The country trades duty-free within the EU, votes on common rules and contributes to the EU budget. It can draw funding for agriculture, regions and research.</p>
      <p v-else-if="eu.stage === 'Former'">The country no longer votes in EU institutions or participates in the common budget.</p>
      <p v-else-if="eu.stage === 'Partner'">The country has no vote in EU institutions. Its access to the single market depends on the EEA agreement.</p>
      <p v-else-if="eu.stage === 'Suspended'">Accession talks are suspended. The country has no EU vote and receives no pre-accession aid during suspension.</p>
      <p v-else>The country can receive pre-accession aid. It has no vote in the Council or seats in the European Parliament.</p>
      <p v-if="eu.member">Members adapt contract law. Weak checks on government or a suspended legislature reduce alignment. Grants are halved below 75 points and suspended below 50.</p>
      <p v-if="eu.member && eu.alignment > 0 && eu.alignment < 50"><b>EU grants suspended</b></p>
      <p v-else-if="eu.member && eu.alignment >= 50 && eu.alignment < 75"><b>EU grant capacity halved</b></p>
      <p v-if="eu.singleMarket && !eu.dissolved">The single market makes it easier for residents to work in other participating countries.</p>
      <p v-if="eu.schengen && !eu.dissolved">Open borders make migration between Schengen countries easier.</p>
      <p v-if="eu.euro">The country shares monetary policy with the euro area.</p>
      <p v-if="eu.month && eu.funds">
        <b>{{ periodLabel(eu.month) }}</b> · Net EU transfers · {{ usd(eu.funds.net) }}<br>
        Received from the EU · {{ usd(eu.funds.received) }} · Paid to the EU · {{ usd(eu.funds.contribution) }}
      </p>
    </template>
    <p v-else-if="row.status === 'Applicant' || row.status === 'Recommended'">The country has applied for membership and has no vote until admitted.</p>
    <p v-else-if="row.status === 'Suspended' && row.id === 'MERCOSUR'">The country has lost tariff preferences and free movement of workers until its rights are restored.</p>
    <p v-else-if="row.status === 'Suspended' || row.status === 'Withdrawn'">The country has no voting rights in this body under this status.</p>
    <p v-else-if="row.bodyId">Admission gives the country a vote on proposals put to this body.</p>
    <p v-else-if="row.status === 'Former member' || row.status === 'Dissolved'">The country no longer participates in this bloc. Its membership benefits have ended.</p>
    <p v-else-if="row.status !== 'Member'">Participation is restricted. The country has no active membership benefits in the simulation.</p>
    <template v-else-if="row.id === 'UN'">
      <p>Votes affect relations with the sponsor. Members can fund emergency relief. The Security Council can authorize peace monitoring or block new investment in an aggressor state.</p>
      <p>The country has a vote on proposals submitted to the General Assembly.</p>
      <p v-if="org?.councilSeat === 'Permanent'">It also holds a permanent Security Council seat. Its veto can block a substantive resolution.</p>
      <p v-else-if="org?.councilSeat === 'Elected'">It also has a vote on the Security Council as an elected member, without a veto.</p>
      <p v-else>It has no seat on the Security Council on this date.</p>
    </template>
    <p v-else-if="row.id === 'WTO'">The government can request consultations with other members over trade disputes. Unresolved cases can go to a panel and then to appeal. The model caps unilateral increases at 1.5 percentage points. Overdue remedies trigger tariff compensation and a failed compliance review permits retaliation.</p>
    <template v-else-if="row.id === 'NATO'">
      <p>The country can request collective assistance after an external attack. When another member requests help, each government decides how to respond. Entry into the war is voluntary.</p>
      <p>Consultations can help settle a crisis. Refusing assistance costs political support, harms relations with the ally and weakens alliance credibility.</p>
      <p v-if="org?.pactCredibility != null">Alliance credibility · {{ score.format(org.pactCredibility) }} / 100</p>
    </template>
    <template v-else-if="row.id === 'IMF'">
      <p>Membership alone provides no financing. The simulation assesses access to a stabilization program separately during a debt crisis.</p>
      <p>Accepting a program costs one point of government support. The credit line reduces planned civil funding by 3%.</p>
      <p v-if="org?.programMonths">IMF program · months left · {{ org.programMonths }}</p>
      <p v-else-if="org?.programMonths === 0">No stabilization program is active.</p>
    </template>
    <p v-else-if="row.id === 'IBRD'">The bank matches lenders with borrowers for 15-year development loans at 1% annual interest. Administration and corruption affect disbursements for infrastructure, schools, health and reconstruction.</p>
    <p v-else-if="row.id === 'CEFTA' || row.id === 'NAFTA'">Trading partners pay lower duties within the free trade area. Members keep their own tariffs for outside suppliers.</p>
    <p v-else-if="row.id === 'EFTA'">For trade with other members, the base tariff is waived on industrial goods and reduced by 20% on primary products. Members negotiate a joint agreement with an outside partner by consensus.</p>
    <p v-else-if="row.id === 'MERCOSUR'">For trade with other members, the base tariff is reduced by 90% on industrial goods and 70% on primary products. Members coordinate external tariffs and ease labour migration. A constitutional crisis can suspend these rights.</p>
    <p v-else-if="row.id === 'ASEAN'">Tariffs between members fall gradually. Investment along regional supply chains faces fewer barriers.</p>
    <p v-else-if="row.id === 'GCC'">Members ease labour migration and investment. They jointly fund infrastructure and provide emergency grants during crises.</p>
    <p v-else-if="row.id === 'OPEC'">Members set oil quotas together. Actual production affects world prices. Exceeding the quota by more than 0.5% damages relations with other producers.</p>
    <p v-else-if="row.id === 'OSCE'">Members can request mediation. Refusing election observers or having an election annulled harms international reputation.</p>
    <p v-else-if="row.id === 'OAS'">During a constitutional crisis, a two-thirds vote can suspend participation and damage diplomatic relations.</p>
    <p v-else-if="row.id === 'OAU'">Members mediate disputes and pool emergency and reconstruction aid. Establishing the African Union doubles the contribution ceiling.</p>
    <p v-if="org?.successorSince">African Union established · {{ org.successorSince }}</p>
    <p v-if="org?.agreementPartner">Trade agreement · {{ org.agreementPartner }} · {{ org.agreementOn }}</p>
    <p v-for="(action, index) in org?.actions" :key="index">
      <b>{{ action.on }}</b> · {{ action.decision }} <span v-if="action.partner">· {{ action.partner }}</span>
      <span v-if="action.total"> · Votes in favour · {{ action.yes }} / {{ action.total }}</span>
    </p>
    <div v-if="account" class="settlement">
      <b>{{ periodLabel(account.month) }}</b>
      <p v-if="account.reduction != null">Industrial tariff reduction · {{ score.format(100 * account.reduction) }} %</p>
      <p v-if="account.quota != null && account.production != null">Oil quota · {{ score.format(account.quota) }} TWh · Actual production · {{ score.format(account.production) }} TWh</p>
      <p v-if="account.fundDraw != null && account.fundBalance != null">
        IMF credit drawn · {{ compact(account.fundDraw * 1e6) }} {{ account.currency }}<br>
        Outstanding principal · {{ compact(account.fundBalance * 1e6) }} {{ account.currency }}
      </p>
      <p v-if="account.grantsPaid || account.grantsReceived">Grants paid · {{ usd(account.grantsPaid) }} · Grants received · {{ usd(account.grantsReceived) }}</p>
      <p v-if="account.lent || account.receivable || account.serviceReceived">Loans provided · {{ usd(account.lent) }} · Principal owed to this country · {{ usd(account.receivable) }}<br>Repayments and interest received · {{ usd(account.serviceReceived) }}</p>
      <p v-if="account.borrowed || account.outstanding || account.servicePaid">
        Loans drawn · {{ usd(account.borrowed) }} · Outstanding principal · {{ usd(account.outstanding) }}<br>
        Principal and interest paid · {{ usd(account.servicePaid) }}
      </p>
      <p v-for="purpose in account.projects" :key="purpose">{{ purpose }}</p>
    </div>
    <p v-if="org?.blocCohesion != null && !eu">Trade disputes and broken commitments between members weaken the bloc. Low cohesion can lead to withdrawals or dissolution.</p>
    <p v-if="org?.blocCohesion != null">Bloc cohesion · {{ score.format(org.blocCohesion) }} / 100</p>
    <p v-if="org?.openingTies">
      Shared membership raised the initial estimate of relations with other members. The weight is applied only at the start of the game.
      <br>Weight in the estimate · {{ org.openingTies.weight }} · Combined limit for all organizations · {{ org.openingTies.limit }}
    </p>
  </div>
</template>

<style scoped>
.membership-effects { padding-bottom: 8px; margin-bottom: 8px; border-bottom: 1px solid var(--line); line-height: 1.45; }
.settlement { margin-top: 6px; padding: 6px 8px; border-left: 2px solid var(--mint); }
.membership-effects strong { color: var(--mint); }
.membership-effects p { margin: 4px 0 0; }
</style>
