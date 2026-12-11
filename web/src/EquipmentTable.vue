<script setup lang="ts">
import type { ArmyEquipment, RegionalAirDefense } from './api'
import EquipmentIcon from './EquipmentIcon.vue'
import { equipmentNames, equipmentTypeNames } from './equipment'

defineProps<{ equipment: ArmyEquipment[]; airDefense?: RegionalAirDefense | null }>()

const number = new Intl.NumberFormat('en')
</script>

<template>
  <table class="equipment-inventory" aria-label="Equipment inventory">
    <thead>
      <tr><th scope="col">Type</th><th scope="col">Quantity</th><th scope="col">Tech power</th></tr>
    </thead>
    <tbody>
      <template v-for="item in equipment" :key="item.category + '/' + (item.model ?? '') + '/' + (item.purchased ?? false)">
        <tr>
          <th scope="row">
            <span class="equipment-type">
              <EquipmentIcon v-if="item.category !== 'Artillery'" :category="item.category" :model="item.model" />
              <span>
                {{ item.model ?? equipmentNames[item.category] }}
                <small v-if="item.purchased">Purchased</small>
                <small v-if="item.model">{{ item.type ? equipmentTypeNames[item.type] : equipmentNames[item.category] }}</small>
              </span>
            </span>
          </th>
          <td>
            {{ item.count == null ? 'Rated category' : number.format(item.count) }}
          </td>
          <td>
            <span v-if="item.level != null" class="equipment-score">{{ item.level }}<span> / 100</span></span>
            <span v-else-if="item.groups?.length">By type</span>
            <span v-else-if="item.count === 0">Not applicable</span>
          </td>
        </tr>
        <tr v-if="item.groups?.length">
          <td colspan="3" class="equipment-details">
            <details>
              <summary :aria-label="equipmentNames[item.category] + (item.purchased ? ' purchase breakdown' : ' breakdown')">
                {{ item.purchased ? 'Purchased groups' : 'Breakdown by type' }}
              </summary>
              <p>Compare tech power within the same type.</p>
              <table :aria-label="equipmentNames[item.category] + ' tech groups'">
                <thead>
                  <tr><th scope="col">Type</th><th scope="col">Quantity</th><th scope="col">Tech power</th></tr>
                </thead>
                <tbody>
                  <tr v-for="group in item.groups" :key="group.type + '/' + group.techPower">
                    <th scope="row">{{ equipmentTypeNames[group.type] }}</th>
                    <td>
                      {{ number.format(group.count) }}
                      <small v-if="group.readyCount != null">{{ number.format(group.readyCount) }} crewed</small>
                    </td>
                    <td class="equipment-score">{{ group.techPower }}<span> / 100</span></td>
                  </tr>
                </tbody>
              </table>
            </details>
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
.equipment-score {
  white-space: nowrap;
}
.equipment-inventory .equipment-details {
  text-align: left;
}
.equipment-details summary {
  cursor: pointer;
}
.equipment-details p {
  margin: .45rem 0;
  font-size: .85rem;
}
</style>
