<script setup lang="ts">
import { computed, ref } from 'vue'
import type { ArmyEquipment, RegionalAirDefense } from './api'
import EquipmentIcon from './EquipmentIcon.vue'
import { equipmentNames, equipmentTypeNames } from './equipment'
import { t } from './observer/locale'
import { prefs } from './observer/preferences'

const props = defineProps<{ equipment: ArmyEquipment[]; airDefense?: RegionalAirDefense | null; byGroup?: boolean }>()

const number = computed(() => new Intl.NumberFormat(prefs.language))
type InventoryRow = ArmyEquipment & { readyCount?: number | null; span?: number }
// Fleet totals are already in the summary. A category's rating can differ
// from the tech power of the groups actually present in this area.
function groupRows(item: ArmyEquipment) {
  if (!item.groups?.length) return [item]
  const result: InventoryRow[] = []
  let head: InventoryRow | undefined
  for (const group of item.groups) {
    const row = { ...item, groups: null, type: group.type, count: group.count,
      level: group.techPower, readyCount: group.readyCount, span: 0 }
    if (!head || head.type !== row.type) head = row
    head.span = (head.span ?? 0) + 1
    result.push(row)
  }
  return result
}
const rows = computed<InventoryRow[]>(() => props.byGroup ? props.equipment.flatMap(groupRows) : props.equipment)
const expanded = ref(new Set<string>())
const keyOf = (item: InventoryRow) => [item.category, item.model, item.purchased, item.type, item.level].join('/')
function toggle(item: InventoryRow) {
  const key = keyOf(item)
  if (expanded.value.has(key)) expanded.value.delete(key)
  else expanded.value.add(key)
}
</script>

<template>
  <table class="equipment-inventory" :class="{ grouped: byGroup }" aria-label="Equipment inventory">
    <thead>
      <tr><th scope="col">Type</th><th scope="col">Quantity</th><th scope="col">Tech power</th></tr>
    </thead>
    <tbody>
      <template v-for="item in rows" :key="keyOf(item)">
        <tr>
          <th v-if="item.span !== 0" scope="row" :rowspan="item.span">
            <span class="equipment-type">
              <EquipmentIcon :category="item.category" :model="item.model" :type="item.type" />
              <span>
                {{ item.model ?? (byGroup && item.type ? equipmentTypeNames[item.type] : equipmentNames[item.category]) }}
                <small v-if="item.purchased">Purchased</small>
                <small v-if="item.model">{{ item.type ? equipmentTypeNames[item.type] : equipmentNames[item.category] }}</small>
              </span>
            </span>
          </th>
          <td>
            {{ item.count == null ? 'Rated category' : number.format(item.count) }}
            <small v-if="item.readyCount != null">{{ number.format(item.readyCount) }} crewed</small>
          </td>
          <td>
            <span v-if="item.level != null" class="equipment-score">{{ item.level }}<span> / 100</span></span>
            <button
              v-if="item.groups?.length" type="button" class="text-button breakdown"
              :aria-expanded="expanded.has(keyOf(item))"
              :aria-label="t(equipmentNames[item.category]) + ' ' + t(item.purchased ? 'purchase breakdown' : 'breakdown')"
              @click="toggle(item)"
            >{{ t(item.purchased ? 'Purchased groups' : 'By type') }}</button>
            <span v-else-if="item.level == null">{{ item.count === 0 ? t('Not applicable') : '—' }}</span>
          </td>
        </tr>
        <tr v-if="item.groups?.length && expanded.has(keyOf(item))">
          <td colspan="3" class="equipment-details">
            <p>Compare tech power within the same type.</p>
            <EquipmentTable
              :aria-label="t(equipmentNames[item.category]) + ' ' + t('tech groups')"
              :equipment="[{ ...item, model: null, purchased: false }]" by-group
            />
          </td>
        </tr>
      </template>
      <tr v-if="airDefense && airDefense.systems > 0">
        <th scope="row">
          <span class="equipment-type">
            <EquipmentIcon category="AirDefense" :model="null" />
            Air defense systems
          </span>
        </th>
        <td>{{ number.format(airDefense.systems) }}</td>
        <td class="equipment-score">{{ airDefense.level }}<span> / 100</span></td>
      </tr>
      <tr v-if="airDefense && airDefense.missileDefenseSystems > 0">
        <th scope="row">
          <span class="equipment-type">
            <EquipmentIcon category="AirDefense" :model="null" />
            Missile defense systems
          </span>
        </th>
        <td>{{ number.format(airDefense.missileDefenseSystems) }}</td>
        <td class="equipment-score">{{ airDefense.missileDefenseLevel }}<span> / 100</span></td>
      </tr>
    </tbody>
  </table>
</template>

<style scoped>
.equipment-inventory th + th,
.equipment-inventory td {
  text-align: right;
  vertical-align: middle;
  font-variant-numeric: tabular-nums;
}
.equipment-type {
  display: flex;
  align-items: center;
  gap: .55rem;
  overflow-wrap: anywhere;
}
.equipment-inventory small,
.equipment-inventory a {
  display: block;
}
.equipment-inventory small,
.equipment-score span,
.equipment-details p {
  color: var(--muted);
  font-weight: normal;
}
.equipment-type svg {
  flex: none;
  width: 2rem;
  height: 1.75rem;
  padding: .2rem;
  border-radius: .35rem;
  background: #29444a;
  color: #b6e3d3;
}
.equipment-inventory thead th:nth-child(2),
.equipment-score {
  white-space: nowrap;
}
.equipment-details .equipment-type svg {
  width: 1.6rem;
  height: 1.4rem;
}
.equipment-inventory .breakdown { display: block; margin-inline-start: auto; padding: 2px 0; min-height: 28px; text-align: right; }
.breakdown::before { content: '▸'; margin-inline-end: .3em; }
.breakdown[aria-expanded=true]::before { content: '▾'; }
.equipment-inventory td.equipment-details { background: var(--raised); text-align: left; }
.equipment-details p {
  margin: .45rem 0;
  font-size: .85rem;
}
</style>
