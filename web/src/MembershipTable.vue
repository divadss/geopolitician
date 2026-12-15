<script setup lang="ts">
import { ref, watch } from 'vue'
import type { EuropeanProfile, TerritoryProfile } from './api'
import MembershipEffects from './MembershipEffects.vue'

export interface MembershipRow {
  id: string
  name: string
  status: string
  since: string | null
  detail?: string | null
  memberCount?: number
  memberSince?: string | null
  organization?: NonNullable<TerritoryProfile['organizations']>[number]
  europe?: EuropeanProfile
  bodyId?: string
}
const props = defineProps<{ rows: MembershipRow[]; focusId?: string }>()
const table = ref<HTMLTableElement>()
const expanded = ref(new Set<string>())
function toggle(id: string) {
  if (expanded.value.has(id)) expanded.value.delete(id)
  else expanded.value.add(id)
}
watch([table, () => props.focusId], ([element, id]) => {
  if (!element || !id) return
  const button = element.querySelector<HTMLButtonElement>(`[data-organization="${CSS.escape(id)}"]`)
  if (!button) return
  expanded.value.add(id)
  button.focus({ preventScroll: true })
  button.scrollIntoView({ block: 'start' })
}, { flush: 'post' })
</script>

<template>
  <table ref="table" class="memberships">
    <thead>
      <tr><th scope="col">Organization</th><th scope="col">Status</th><th scope="col">Since</th></tr>
    </thead>
    <tbody v-for="row in rows" :key="row.id">
      <tr>
        <th scope="row">
          <button
            type="button" class="text-button" :data-organization="row.id"
            :aria-expanded="expanded.has(row.id)" @click="toggle(row.id)"
          >{{ row.name }}</button>
        </th>
        <td>{{ row.status }}</td>
        <td><time v-if="row.since" :datetime="row.since">{{ row.since }}</time><template v-else>—</template></td>
      </tr>
      <tr v-if="expanded.has(row.id)">
        <td colspan="3" class="membership-detail">
          <MembershipEffects :row="row" />
          <slot :name="row.id">
            <p v-if="row.detail">{{ row.detail }}</p>
            <p v-if="row.memberSince && row.memberSince !== row.since">Member since {{ row.memberSince }}</p>
            <p v-if="row.memberCount != null">Members · {{ row.memberCount }}</p>
          </slot>
        </td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
.memberships :is(th, td) { padding: 4px 8px; overflow-wrap: anywhere; }
.memberships :is(th, td):nth-child(2) { width: 28%; text-align: left; }
.memberships :is(th, td):nth-child(3) { width: 1%; white-space: nowrap; }
.memberships button {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  min-height: 24px;
  text-align: left;
  font: inherit;
}
.memberships button::before {
  content: '';
  flex: none;
  width: 6px;
  height: 6px;
  border: solid currentColor;
  border-width: 0 1.5px 1.5px 0;
  transform: rotate(-45deg);
}
.memberships button[aria-expanded=true]::before { transform: rotate(45deg); }
.memberships .membership-detail { padding: 8px 12px; background: var(--raised); text-align: left; }
.membership-detail p { margin: 3px 0; }
@container (max-width: 420px) {
  .memberships :is(th, td) { padding-inline: 4px; }
  .memberships button { min-height: 32px; }
}
</style>
