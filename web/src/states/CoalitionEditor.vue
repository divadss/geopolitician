<script setup lang="ts">
import { computed } from 'vue'
import { term } from './actions'
import { dated } from './catalog'
import CoalitionBalance from './CoalitionBalance.vue'
import ParliamentChart from './ParliamentChart.vue'
import type { Cabinet, CoalitionSeat } from './model'

const props = defineProps<{ cabinet: Cabinet }>()
const members = defineModel<CoalitionSeat[]>({ required: true })
const groups = computed(() => (props.cabinet.people.parties ?? [])
  .filter(p => p.seats && p.id !== props.cabinet.office.party)
  .sort((a, b) => b.seats - a.seats || a.name.localeCompare(b.name)))
const seats = (id: string | null) => props.cabinet.people.parties?.find(p => p.id === id)?.seats ?? 0
const own = computed(() => seats(props.cabinet.office.party))
const full = computed(() => members.value.filter(m => !m.outside).length >= (props.cabinet.people.ministries?.length ?? 0))
const byId = (id: string) => members.value.find(m => m.party === id)
const agenda = computed(() => props.cabinet.office.goals.filter(g => g.status === 'open' &&
  Date.parse(g.deadline) - Date.parse(props.cabinet.state.date) > 7 * 86400000))
function set(id: string, field: 'mode' | 'portfolio' | 'pledge', event: Event) {
  const value = (event.target as HTMLSelectElement).value
  const rest = members.value.filter(m => m.party !== id)
  const updated = { party: id, outside: false, ...byId(id) }
  if (field === 'mode') {
    if (!value) {
      members.value = rest
      return
    }
    updated.outside = value === 'support'
    if (updated.outside) delete updated.portfolio
  } else updated[field] = value || undefined
  members.value = [...rest, updated]
}
</script>

<template>
  <div class="state-coalition" data-testid="coalition-editor">
    <CoalitionBalance :cabinet="cabinet" :members="members" />
    <ParliamentChart v-if="cabinet.office.party" :people="cabinet.people" :partners="members" :draft="cabinet.office.party" />
    <p v-if="!own">Your party has no seats in this chamber.</p>
    <p v-else-if="!groups.length">No other party holds seats.</p>
    <template v-else>
      <small>Outside parties back confidence and supply. They receive no ministry. All parties still have to agree.</small>
      <small v-if="full">All ministries are allocated. Further parties may join as outside supporters.</small>
      <article v-for="group in groups" :key="group.id" class="state-file">
        <label class="role">
          <span>{{ group.name }} · {{ group.seats }}</span>
          <select :value="byId(group.id) ? byId(group.id)?.outside ? 'support' : 'cabinet' : ''" @change="set(group.id,'mode',$event)">
            <option value="">Opposition</option>
            <option value="cabinet" :disabled="full && byId(group.id)?.outside !== false">Cabinet</option>
            <option value="support">Outside support</option>
          </select>
        </label>
        <div v-if="byId(group.id)" class="state-fields">
          <label v-if="!byId(group.id)?.outside && cabinet.people.ministries?.length">Reserved ministry
            <select :value="byId(group.id)?.portfolio ?? ''" @change="set(group.id,'portfolio',$event)">
              <option value="">Allocate by seats</option>
              <option
                v-for="m in cabinet.people.ministries" :key="m.office" :value="m.office"
                :disabled="members.some(s => s.party !== group.id && s.portfolio === m.office)"
              >{{ term(m.office) }}</option>
            </select>
          </label>
          <label>Binding commitment
            <select :value="byId(group.id)?.pledge ?? ''" @change="set(group.id,'pledge',$event)">
              <option value="">None</option>
              <option v-for="g in agenda" :key="g.metric" :value="g.metric">{{ term(g.metric) }} · {{ dated(g.deadline) }}</option>
            </select>
          </label>
        </div>
      </article>
    </template>
    <small>A broken promise or loss of the agreed ministry ends the partner's support.</small>
  </div>
</template>

<style scoped>
.state-coalition .role { display:grid; grid-template-columns: minmax(0,1fr) minmax(110px, 42%); align-items:center; gap:12px }
.role span { font-weight:600; overflow-wrap:anywhere; color:var(--text) }
.state-coalition .state-fields { grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr)) }
</style>
