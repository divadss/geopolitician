<script setup lang="ts">
import { localRegion } from './observer/place-names'
import CreditButton from './CreditButton.vue'
import { percentLabel, numberFormat, dateFormat } from './format'
import { computed, ref } from 'vue'
import type { Country, HealthcareRoute, Region, ServiceCapacity } from './api'
import { formatMoney } from './money'

const props = defineProps<{
  country: Country
  region: Region | undefined
  routes: HealthcareRoute[]
}>()
const emit = defineEmits<{ cause: [id: string] }>()
const numbers = numberFormat({ maximumFractionDigits: 2 })
const dates = dateFormat({ month: 'long', year: 'numeric', timeZone: 'UTC' })
const scope = computed(() => new Set(props.region ? [props.region.id] : props.country.regions.map(region => region.id)))
const showUnused = ref(false)
const routes = computed(() => props.routes.filter(route => scope.value.has(route.residence.id) || scope.value.has(route.provider.id)))
const school = computed(() => props.region?.publicServices?.education)
const care = computed(() => props.region?.publicServices?.healthcare)
const summary = computed(() => props.country.services)
function capacityRows(capacity: ServiceCapacity) {
  return [
    ['Funded capacity', numbers.format(capacity.fundedUnits)],
    ['Physical capacity', numbers.format(capacity.physicalUnits)],
    ['Staff capacity', numbers.format(capacity.staffedUnits)],
    ['Staff (full-time equivalents)', numbers.format(capacity.staffFte)],
    ['Usable capacity', numbers.format(capacity.usableUnits)],
    ['Monthly appropriation', formatMoney(capacity.monthlyAppropriation, props.country.currency, props.country.unitsPerDollar)],
  ] as const
}
function month(value: string) { return dates.format(new Date(value + 'T00:00:00Z')) }
const percent = percentLabel
</script>

<template>
  <section aria-label="Public services">
    <dl v-if="!region && summary" aria-label="National service coverage">
      <div v-if="summary.educationCoverage !== null">
        <dt>School intake coverage</dt><dd>{{ percent(summary.educationCoverage) }}<CreditButton metric="education" /></dd>
      </div>
      <div v-if="summary.healthcareCoverage !== null">
        <dt>Resident healthcare coverage</dt><dd>{{ percent(summary.healthcareCoverage) }}<CreditButton metric="health" /></dd>
      </div>
    </dl>

    <section v-if="school" aria-label="School admissions">
      <h3>School admissions</h3>
      <p class="comparison-note">{{ month(school.intakeMonth) }} annual intake.</p>
      <dl>
        <div><dt>Applicants</dt><dd>{{ numbers.format(school.capacity.demand) }}</dd></div>
        <div v-for="[label, value] in capacityRows(school.capacity)" :key="label"><dt>{{ label }}</dt><dd>{{ value }}<CreditButton v-if="label === 'Physical capacity'" metric="schoolPlaces" /></dd></div>
        <div><dt>Admitted</dt><dd>{{ numbers.format(school.admitted) }}</dd></div>
        <div><dt>Applicants without places</dt><dd>{{ numbers.format(school.unmetDemand) }}</dd></div>
      </dl>
      <button v-if="school.causeId" class="cause-link" @click="emit('cause', school.causeId)">Why are fewer school places available? →</button>
    </section>
    <p v-else-if="region" class="comparison-note">The annual school intake appears after it closes in participating regions.</p>

    <section v-if="care" aria-label="Healthcare access">
      <h3>Healthcare access</h3>
      <p class="comparison-note">{{ month(care.month) }} monthly treatments.</p>
      <dl>
        <div><dt>Resident demand</dt><dd>{{ numbers.format(care.capacity.demand) }}</dd></div>
        <div v-for="[label, value] in capacityRows(care.capacity)" :key="label"><dt>{{ label }}</dt><dd>{{ value }}<CreditButton v-if="label === 'Staff (full-time equivalents)'" metric="medicalStaff" /></dd></div>
        <div v-if="care.careQuality != null"><dt>Care quality</dt><dd>{{ percent(care.careQuality) }}</dd></div>
        <div v-if="care.insuredShare != null"><dt>Health insurance coverage</dt><dd>{{ percent(care.insuredShare) }}</dd></div>
        <div><dt>Local treatments for residents</dt><dd>{{ numbers.format(care.treatedLocally) }}</dd></div>
        <div><dt>Treatments outside the region</dt><dd>{{ numbers.format(care.treatedElsewhere) }}</dd></div>
        <div><dt>Treatments for residents</dt><dd>{{ numbers.format(care.residentTreatments) }}</dd></div>
        <div><dt>Unmet resident demand</dt><dd>{{ numbers.format(care.unmetDemand) }}</dd></div>
        <div><dt>Treatments for nonresidents</dt><dd>{{ numbers.format(care.incomingTreatments) }}</dd></div>
        <div><dt>Care provided in this region</dt><dd>{{ numbers.format(care.careProvided) }}</dd></div>
        <div><dt>Unused local capacity</dt><dd>{{ numbers.format(care.unusedCapacity) }}</dd></div>
      </dl>
      <button v-if="care.causeId" class="cause-link" @click="emit('cause', care.causeId)">Why did fewer referrals go ahead? →</button>
    </section>
    <p v-else-if="region" class="comparison-note">Healthcare accounts appear after a month closes in participating regions.</p>

    <template v-if="routes.length">
      <h3>Care connections</h3>
      <label v-if="routes.some(r=>!r.treated)"><input v-model="showUnused" type="checkbox"> Show unused routes ({{ routes.filter(r=>!r.treated).length }})</label>
      <p v-if="!showUnused && !routes.some(r=>r.treated)" class="comparison-note">No referrals this month.</p>
      <table v-else aria-label="Healthcare referral routes">
        <thead><tr><th scope="col">Residence to provider</th><th scope="col">Treatments / limit</th><th scope="col">Travel</th></tr></thead>
        <tbody>
          <tr v-for="route in routes.filter(r=>showUnused || r.treated)" :key="route.residence.id + '/' + route.provider.id">
            <th scope="row">{{ localRegion(route.residence) }} → {{ localRegion(route.provider) }}</th>
            <td>{{ numbers.format(route.treated) }} / {{ numbers.format(route.capacity) }}</td>
            <td>{{ route.travelMinutes }} min</td>
          </tr>
        </tbody>
      </table>
    </template>

    <p v-if="!region && !summary" class="comparison-note">No settled service report for this country.</p>
  </section>
</template>
