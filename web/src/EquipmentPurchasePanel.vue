<script setup lang="ts">
import { computed, ref } from 'vue'
import { request } from './api'
import type { CrewSource, EquipmentType, RegionalArmy } from './api'
import { equipmentTypeNames } from './equipment'
import { formatMoney } from './money'

const props = defineProps<{ army: RegionalArmy; worldId: string; canControl: boolean }>()
const emit = defineEmits<{ ordered: [] }>()
const type = ref<EquipmentType | ''>('')
const quantity = ref(1)
const techPower = ref(50)
const crewSource = ref<CrewSource>('Infantry')
const pending = ref(false)
const message = ref('')
const procurement = computed(() => props.army.procurement)
const selected = computed(() => procurement.value.offers.find(offer => offer.type === type.value))
const unitPrice = computed(() => (selected.value?.basePrice ?? 0) * (0.5 + techPower.value / 100))
const totalPrice = computed(() => unitPrice.value * quantity.value)
const crew = computed(() => (selected.value?.crewPerUnit ?? 0) * quantity.value)
const availableCrew = computed(() => crewSource.value === 'Infantry' ? procurement.value.infantry : procurement.value.unallocated)
const valid = computed(() => !!selected.value && Number.isInteger(quantity.value) && quantity.value > 0 &&
  Number.isInteger(techPower.value) && techPower.value >= 0 && techPower.value <= 100 &&
  totalPrice.value <= procurement.value.availableBudget + 1e-9 && crew.value <= availableCrew.value)
const number = new Intl.NumberFormat('en')

function money(value: number) {
  return formatMoney(value * 1_000_000, procurement.value.currencyId, procurement.value.unitsPerDollar, 'units')
}

async function order() {
  if (!props.canControl || !procurement.value.canOrder || !valid.value || pending.value) return
  pending.value = true
  message.value = ''
  try {
    await request('/' + encodeURIComponent(props.worldId) + '/commands', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        id: crypto.randomUUID(), kind: 'equipment-buy',
        equipment: { countryId: props.army.countryId, regionId: props.army.regionId, type: type.value,
          quantity: quantity.value, techPower: techPower.value, crewSource: crewSource.value, expectedRevision: props.army.revision },
      }),
    })
    message.value = 'Order recorded.'
    emit('ordered')
  } catch (reason) {
    message.value = reason instanceof Error ? reason.message : String(reason)
  } finally {
    pending.value = false
  }
}
</script>

<template>
  <section
    v-if="(canControl && procurement.canOrder && procurement.offers.length) || procurement.orders.length"
    class="equipment-procurement" aria-label="Equipment procurement"
  >
    <h3>Equipment procurement</h3>
    <form v-if="canControl && procurement.canOrder && procurement.offers.length" @submit.prevent="order">
      <p>Available defense investment budget · {{ money(procurement.availableBudget) }}</p>
      <div class="order-fields">
        <label>
          Equipment type
          <select v-model="type" required>
            <option value="" disabled>Choose equipment</option>
            <option v-for="offer in procurement.offers" :key="offer.type" :value="offer.type">
              {{ equipmentTypeNames[offer.type] }}
            </option>
          </select>
        </label>
        <label>Quantity<input v-model.number="quantity" type="number" min="1" step="1" required></label>
        <label>Tech power<input v-model.number="techPower" type="number" min="0" max="100" step="1" required></label>
        <label>
          Crew source
          <select v-model="crewSource">
            <option value="Infantry">Local infantry · {{ number.format(procurement.infantry) }}</option>
            <option value="Unallocated">Unassigned personnel · {{ number.format(procurement.unallocated) }}</option>
          </select>
        </label>
      </div>
      <p v-if="selected">{{ money(unitPrice) }} per unit · {{ money(totalPrice) }} total · {{ number.format(crew) }} crew required</p>
      <p>Pending orders are checked at the monthly budget settlement.</p>
      <button type="submit" :disabled="!valid || pending">Order equipment</button>
      <p v-if="message" role="status">{{ message }}</p>
    </form>
    <p v-if="procurement.lastSpending > 0">Equipment spending last month · {{ money(procurement.lastSpending) }}</p>
    <ul v-if="procurement.orders.length" aria-label="Equipment orders">
      <li v-for="{ order: entry, region } in procurement.orders" :key="entry.id">
        {{ number.format(entry.quantity) }} × {{ equipmentTypeNames[entry.type] }} · {{ entry.techPower }} / 100
        · {{ region }} · {{ entry.status }}
        <template v-if="entry.settledOn"> · {{ entry.settledOn }}</template>
        <template v-if="entry.reason"> · {{ entry.reason }}</template>
      </li>
    </ul>
  </section>
</template>

<style scoped>
.equipment-procurement {
  margin-block: 1.15rem;
}
.order-fields {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(100%, 10rem), 1fr));
  gap: .55rem;
}
.order-fields label {
  display: grid;
  gap: .25rem;
}
.order-fields input,
.order-fields select {
  min-width: 0;
  width: 100%;
}
</style>
