<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ApiError, request } from './api'

type Place = { id: string; name: string }
type Metric = { id: string; group: string; label: string; mode: 'factor' | 'pp' | 'points'; price: number; regional: boolean }
type Policy = { enabled: boolean; version: number; prices: Record<string, number> }
type Catalog = { accountId: string; branchId: string; policy: Policy; metrics: Metric[]; partners: Place[]; parties: Place[] }
type Order = {
  id: string; branch: string; version: number; direction: number; credits: number; country: string
  metric: string; region?: string; partner?: string; party?: string; confirmWar: boolean
}
type Change = { metric: string; before: number; after: number; unit: string }
type Receipt = { eventId: string; date: string; order: Order; declaresWar: boolean; changes: Change[] }
type News = { id: string; title: string; date: string; explanation: string; regionId?: string }
type Tab = 'edit' | 'mine' | 'history' | 'admin'

const props = defineProps<{
  country: string; name: string; region?: Place; world: string; date: string
  balance: number | null; admin: boolean; paused: boolean
}>()
const emit = defineEmits<{ applied: [] }>()
const base = '/' + encodeURIComponent(props.world) + '/interventions'
const dialog = ref<HTMLDialogElement>()
const visible = ref(false)
const tab = ref<Tab>('edit')
const catalog = ref<Catalog>()
const metric = ref('perCapita')
const local = ref(false)
const partner = ref('')
const party = ref('')
const amount = ref(100)
const direction = ref(1)
const confirmed = ref(false)
const preview = ref<Receipt>()
const paid = ref<Receipt>()
const retry = ref<Order>()
function pendingKey(scope: Catalog) {
  return 'worldsim.payment.' + scope.accountId + '.' + props.world
}
function pending(scope: Catalog): Order | undefined {
  const saved = localStorage.getItem(pendingKey(scope))
  return saved ? JSON.parse(saved) as Order : undefined
}
function resolved(scope: Catalog, order: Order) {
  if (pending(scope)?.id === order.id) localStorage.removeItem(pendingKey(scope))
  retry.value = undefined
}
async function checkReceipt(scope: Catalog, order: Order, seq: number) {
  const result = await request<{ receipt?: Receipt }>(base + '/receipt/' + encodeURIComponent(order.id))
  if (seq !== serial) return
  if (result.receipt) {
    paid.value = result.receipt
    resolved(scope, order)
    message.value = 'Předchozí platba už proběhla. Další kredity se neodečetly.'
    emit('applied')
  } else {
    message.value = 'Server zatím nemá účtenku. Vyčkejte nebo zopakujte původní požadavek.'
  }
}
const history = ref<News[]>([])
const mine = ref<Receipt[]>([])
const offset = ref(0)
const message = ref('')
const error = ref('')
const rejected = ref('')
const loading = ref(false)
const busy = ref(false)
const price = ref(0)
const enabled = ref(false)
const fmt = new Intl.NumberFormat('cs-CZ', { maximumSignificantDigits: 12 })
const selected = computed(() => catalog.value?.metrics.find(x => x.id === metric.value))
const available = computed(() => (catalog.value?.metrics ?? []).filter(m =>
  tab.value === 'admin' || (!local.value || m.regional) && (m.id !== 'party' || (catalog.value?.parties.length ?? 0) > 1)))
const groups = computed(() => [...new Set(available.value.map(m => m.group))])
const bilateral = computed(() => ['opinion', 'trust'].includes(metric.value))
const canEdit = computed(() => !props.date && props.balance != null)
const unitPrice = computed(() => catalog.value?.policy.prices[metric.value] ?? selected.value?.price ?? 0)
const unit = computed(() => selected.value?.mode === 'pp' ? '1 procentní bod' : selected.value?.mode === 'factor' ? '+10 %' : '1 bod')
const cost = computed(() => unitPrice.value * (selected.value?.mode === 'factor' ? 10 : 1))
const label = (id: string) => catalog.value?.metrics.find(x => x.id === id)?.label ?? id
function number(n: number, unit: string) {
  return unit === 'share' ? fmt.format(n * 100) + ' %' : fmt.format(n) + ' ' + unit
}
function post<T>(path: string, value: unknown) {
  return request<T>(base + path, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(value) })
}
function problem(e: unknown) {
  return e instanceof ApiError ? e.message : 'Spojení se serverem se přerušilo. Zkuste to znovu.'
}
const draft = computed<Order | undefined>(() => {
  const data = catalog.value
  if (!visible.value || tab.value !== 'edit' || !canEdit.value || !data?.policy.enabled || props.paused ||
    !Number.isSafeInteger(amount.value) || amount.value <= 0 || busy.value || retry.value || paid.value) return
  return {
    id: crypto.randomUUID(), branch: data.branchId, version: data.policy.version, country: props.country,
    metric: metric.value, region: local.value ? props.region?.id : undefined, direction: direction.value,
    partner: bilateral.value ? partner.value : undefined, party: metric.value === 'party' ? party.value : undefined,
    credits: amount.value, confirmWar: false,
  }
})
watch(draft, (order, _, cleanup) => {
  confirmed.value = false
  preview.value = undefined
  if (!order) return
  error.value = ''
  let stale = false
  const timer = setTimeout(async () => {
    try {
      const result = await post<Receipt>('/preview', order)
      if (!stale) preview.value = result
    } catch (e) { if (!stale) error.value = problem(e) }
  }, 200)
  cleanup(() => { stale = true; clearTimeout(timer) })
})
watch([metric, unitPrice], () => { price.value = unitPrice.value })
watch([metric, direction, amount, partner, party, local], () => { rejected.value = '' })
watch(local, active => { if (active && !selected.value?.regional) metric.value = 'perCapita' })
let serial = 0
async function show(section: Tab, start = 0) {
  const seq = ++serial
  tab.value = section
  offset.value = start
  loading.value = true
  paid.value = undefined
  error.value = message.value = rejected.value = ''
  const query = '?country=' + encodeURIComponent(props.country)
  try {
    if (section === 'history') {
      const rows = await request<News[]>(base + '/history' + query + '&offset=' + start + (props.date ? '&date=' + props.date : ''))
      if (seq === serial) history.value = rows
    } else if (section === 'mine') {
      const rows = await request<Receipt[]>(base + '/mine?offset=' + start)
      if (seq === serial) mine.value = rows
    } else {
      catalog.value = undefined
      const data = await request<Catalog>(base + query)
      if (seq !== serial) return
      if (!data.partners.some(p => p.id === partner.value)) partner.value = data.partners[0]?.id ?? ''
      if (!data.parties.some(p => p.id === party.value)) party.value = data.parties[0]?.id ?? ''
      if (section === 'edit') retry.value = pending(data)
      catalog.value = data
      enabled.value = data.policy.enabled
      price.value = unitPrice.value
      if (local.value && !selected.value?.regional && section === 'edit') metric.value = 'perCapita'
      if (section === 'edit' && retry.value) await checkReceipt(data, retry.value, seq)
    }
  } catch (e) { if (seq === serial) error.value = problem(e) }
  finally { if (seq === serial) loading.value = false }
}
function open(key = 'perCapita', counterpart?: string) {
  visible.value = true
  local.value = !!props.region && !counterpart
  if (counterpart) partner.value = counterpart
  metric.value = key
  direction.value = 1
  amount.value = 100
  void show(canEdit.value ? 'edit' : 'history')
  dialog.value?.showModal()
}
defineExpose({ open })
async function apply() {
  const quote = preview.value
  const order = retry.value ?? (quote && { ...quote.order, confirmWar: confirmed.value })
  const scope = catalog.value
  if (!order || !scope || busy.value || props.paused || !canEdit.value) return
  // Write before the POST. A navigation or lost reply must not create another payment ID.
  try {
    const outstanding = pending(scope)
    if (outstanding && outstanding.id !== order.id) {
      await show('edit')
      return
    }
    localStorage.setItem(pendingKey(scope), JSON.stringify(order))
  } catch {
    error.value = 'Prohlížeč nemohl uložit identifikátor platby. Platba nebyla odeslána.'
    return
  }
  busy.value = true
  rejected.value = error.value = ''
  try {
    paid.value = await post<Receipt>('', order)
    resolved(scope, order)
    emit('applied')
  } catch (e) {
    if (e instanceof ApiError && e.status === 409) resolved(scope, order)
    else retry.value = order
    rejected.value = problem(e)
    emit('applied')
  } finally { busy.value = false }
}
async function save() {
  const data = catalog.value
  if (!data || busy.value) return
  busy.value = true
  error.value = message.value = rejected.value = ''
  try {
    data.policy = await post<Policy>('/policy', { ...data.policy, enabled: enabled.value,
      prices: { ...data.policy.prices, [metric.value]: price.value } })
    message.value = 'Pravidla uložena.'
  } catch (e) { error.value = problem(e) }
  finally { busy.value = false }
}
function desired(event: Event) {
  const input = event.target as HTMLInputElement
  const value = input.valueAsNumber
  if (!Number.isFinite(value) || value <= 0) return
  const factor = 1 + direction.value * value / 100
  if (selected.value?.mode === 'factor' && factor <= 0) {
    amount.value = 0
    error.value = 'Procentní pokles musí být menší než 100 %.'
    return
  }
  amount.value = Math.max(1, Math.round(cost.value * (selected.value?.mode === 'factor'
    ? Math.abs(Math.log(factor) / Math.log(1.1)) : value)))
  input.value = ''
}
</script>

<template>
  <dialog ref="dialog" class="influence" aria-labelledby="influence-title" @close="visible = false" @keydown.stop>
    <div class="top">
      <div>
        <small>Zásahy hráčů · {{ date || 'Živý svět' }}</small>
        <h2 id="influence-title">{{ name }}</h2>
      </div>
      <strong v-if="canEdit && balance != null">{{ fmt.format(balance) }} kr.</strong>
      <button aria-label="Zavřít" @click="dialog?.close()">×</button>
    </div>
    <nav>
      <button v-if="canEdit" :aria-pressed="tab === 'edit'" :disabled="busy" @click="show('edit')">Změna</button>
      <button :aria-pressed="tab === 'history'" :disabled="busy" @click="show('history')">Historie země</button>
      <button v-if="canEdit" :aria-pressed="tab === 'mine'" :disabled="busy" @click="show('mine')">Moje útraty</button>
      <button v-if="admin && !date" :aria-pressed="tab === 'admin'" :disabled="busy" @click="show('admin')">Správa</button>
    </nav>
    <div class="body">
      <p v-if="loading" role="status">Načítám…</p>
      <template v-else-if="tab === 'history' || tab === 'mine'">
        <template v-if="tab === 'history'">
          <article v-for="e in history" :key="e.id">
            <small>{{ e.date }} {{ e.regionId }}</small>
            <h3>{{ e.title }}</h3>{{ e.explanation }}
          </article>
          <p v-if="!history.length">V této zemi zatím nikdo nezasáhl.</p>
        </template>
        <template v-else>
          <article v-for="r in mine" :key="r.eventId">
            <small>{{ r.date }} · {{ r.order.country }} {{ r.order.region }} {{ r.order.partner }} {{ r.order.party }}</small>
            <h3>{{ label(r.order.metric) }} · −{{ fmt.format(r.order.credits) }} kr.</h3>
            <details><summary>Výsledek změny</summary>
              <p v-for="c in r.changes" :key="c.metric">{{ label(c.metric) }} · {{ number(c.before,c.unit) }} → {{ number(c.after,c.unit) }}</p>
            </details>
          </article>
          <p v-if="!mine.length">Žádné platby na této stránce.</p>
        </template>
        <button v-if="offset" @click="show(tab, offset - 50)">Novější</button>
        <button v-if="(tab === 'history' ? history : mine).length === 50" @click="show(tab, offset + 50)">Starší</button>
      </template>
      <template v-else-if="catalog">
        <small>Verze pravidel {{ catalog.policy.version }} · {{ catalog.policy.enabled ? 'Zásahy povoleny' : 'Zásahy vypnuty' }}</small>
        <div v-if="tab === 'edit' && retry">
          <p>Chybí potvrzení platby za {{ label(retry.metric) }} ve výši {{ retry.credits }} kr.</p>
          <p>{{ retry.country }} {{ retry.region }} {{ retry.partner }} {{ retry.party }} · {{ retry.direction > 0 ? 'Zvýšit' : 'Snížit' }}</p>
          <button :disabled="busy" @click="show('edit')">Ověřit účtenku</button>
          <button :disabled="busy || paused" @click="apply">Zopakovat stejnou platbu</button>
        </div>
        <p v-else-if="tab === 'edit' && !paid && paused" role="status">Simulace je pozastavena. Změny budou dostupné po spuštění.</p>
        <p v-else-if="tab === 'edit' && !paid && !catalog.policy.enabled">Administrátor zásahy vypnul.</p>
        <template v-else>
          <fieldset v-if="!paid" :disabled="busy">
            <label v-if="tab === 'admin'" class="line"><input v-model="enabled" type="checkbox"> Povolit zásahy v tomto světě</label>
            <label v-if="region && tab === 'edit'">Území
              <select v-model="local"><option :value="true">{{ region.name }}</option><option :value="false">{{ name }} · celá země</option></select>
            </label>
            <label>Ukazatel
              <select v-model="metric" aria-label="Ukazatel">
                <optgroup v-for="group in groups" :key="group" :label="group">
                  <option v-for="m in available.filter(m => m.group === group)" :key="m.id" :value="m.id">{{ m.label }}</option>
                </optgroup>
              </select>
            </label>
            <template v-if="tab === 'admin'">
              <label>{{ selected?.mode === 'factor' ? 'Základní cena (desetina ceny za +10 %)' : 'Cena za ' + unit }} v celé zemi (kr.)
                <input v-model.number="price" type="number" min="1" step="1">
              </label>
              <button :disabled="!Number.isSafeInteger(price) || price < 1" @click="save">Uložit pravidla</button>
            </template>
            <template v-else>
              <label v-if="bilateral">Cílová země
                <select v-model="partner"><option v-for="p in catalog.partners" :key="p.id" :value="p.id">{{ p.name }} ({{ p.id }})</option></select>
              </label>
              <label v-if="metric === 'party'">Strana
                <select v-model="party"><option v-for="p in catalog.parties" :key="p.id" :value="p.id">{{ p.name }}</option></select>
              </label>
              <small v-if="metric === 'vacancies'">Změna ovlivní nábor firem podle dostupné pracovní síly. Její vliv se každý měsíc sníží na polovinu.</small>
              <small v-if="metric === 'perCapita'">Polovina částky upraví HDP, druhá polovina opačným směrem upraví populaci.</small>
              <small v-if="local">Cena vychází z podílu regionu na výchozím HDP nebo populaci země. Při výchozích cenách změní 100 kreditů hodnotu nejvýše o 1 % nebo jeden bod.</small>
              <small v-else>{{ unit }} za {{ fmt.format(cost) }} kr.</small>
              <div class="line">
                <button :aria-pressed="direction === -1" @click="direction = -1">− Snížit</button>
                <button :aria-pressed="direction === 1" @click="direction = 1">+ Zvýšit</button>
              </div>
              <div class="line">
                <label>Kredity<input v-model.number="amount" type="number" min="1" step="1"></label>
                <label v-if="!local">Nebo změna ({{ selected?.mode === 'factor' ? '%' : selected?.mode === 'pp' ? 'p. b.' : 'body' }})
                  <input type="number" min="0" step="any" placeholder="Přepočítat cenu" @change="desired">
                </label>
              </div>
              <div class="line">
                <button v-for="n in [100, 1000, 10000, 100000]" :key="n" @click="amount = n">{{ fmt.format(n) }}</button>
                <button :disabled="!balance" @click="amount = balance ?? 0">MAX</button>
              </div>
            </template>
          </fieldset>
          <section v-if="preview || paid" aria-live="polite">
            <small v-if="paid">{{ paid.date }} · {{ paid.order.country }} {{ paid.order.region }} · {{ label(paid.order.metric) }} {{ paid.order.partner }} {{ paid.order.party }}</small>
            <h3>{{ paid ? 'Provedeno · −' + fmt.format(paid.order.credits) + ' kr.' : 'Okamžitý dopad' }}</h3>
            <div v-for="c in (paid ?? preview)?.changes" :key="c.metric" class="change">
              <span>{{ label(c.metric) }}</span>
              <span>{{ number(c.before,c.unit) }} → <b>{{ number(c.after,c.unit) }}</b></span>
            </div>
          </section>
          <template v-if="tab === 'edit' && balance != null">
            <button v-if="paid" class="primary" @click="show('edit')">Další změna</button>
            <template v-else>
              <label v-if="preview?.declaresWar" class="warn line"><input v-model="confirmed" type="checkbox">
                Mínění klesne na −100. Potvrzuji zahájení diplomatické krize. Pokud se vztah nezlepší, {{ name }} po několika dnech vyhlásí válku zemi {{ partner }}.
              </label>
              <small v-if="!Number.isSafeInteger(amount) || amount <= 0">Zadejte kladnou částku v celých kreditech.</small>
              <small v-else-if="amount > balance">Chybí {{ fmt.format(amount - balance) }} kr. Denní příděl je 100 kr.</small>
              <small v-else-if="preview">Zbude {{ fmt.format(balance - amount) }} kr. Změna se přičte k aktuálnímu stavu při potvrzení.</small>
              <button class="primary" :disabled="!preview || amount > balance || busy || (preview.declaresWar && !confirmed)" @click="apply">
                {{ busy ? 'Ukládám…' : 'Potvrdit za ' + fmt.format(amount || 0) + ' kr.' }}
              </button>
            </template>
          </template>
        </template>
      </template>
      <p v-if="message" role="status">{{ message }}</p>
      <p v-if="rejected" class="warn" role="alert">{{ rejected }}</p>
      <p v-if="error" class="warn" role="alert">{{ error }}</p>
      <button v-if="(error || rejected) && !retry && !busy" @click="show(tab, offset)">Načíst znovu</button>
    </div>
  </dialog>
</template>

<style scoped>
.influence { width:min(520px,96vw); max-height:90dvh; margin:auto; padding:0; border:1px solid var(--line); border-radius:15px; background:var(--panel); color:var(--text); font-size:14px; line-height:1.45; box-shadow:0 12px 64px #0008; }
.influence::backdrop { background:#060f18ad }
.influence .top, .line, nav { display:flex; flex-wrap:wrap; gap:7px; align-items:center }
.top { padding:16px 18px 10px }
.top div { flex:1 }
.top strong { color:var(--gold); margin-right:6px }
h2,h3,p { margin:4px 0 }
h2 { font-size:19px }
h3 { font-size:14px; margin-bottom:8px }
nav { padding:0 14px 12px; border-bottom:1px solid var(--line) }
.body { display:grid; gap:14px; padding:18px; overflow-wrap:anywhere }
fieldset { padding:0; margin:0; border:0; min-width:0; display:grid; gap:12px }
label { display:grid; gap:5px; font-size:13px }
small { color:var(--muted); font-size:12px }
.influence :is(button,input,select) { border:1px solid var(--line); background:var(--raised); border-radius:8px; padding:8px; color:inherit; font:inherit; min-width:0 }
.influence :is(input[type=number],select) { width:100%; min-height:40px }
.influence input[type=checkbox] { width:18px; height:18px }
.influence button { cursor:pointer; font-size:13px }
.influence :is(.line,nav) > :is(button,label) { flex:1 1 auto }
.line > label { flex:1; min-width:120px }
.influence button:disabled { opacity:.48; cursor:default }
.influence button:is([aria-pressed=true],:hover:not(:disabled)) { border-color:var(--mint); color:var(--mint) }
.influence button.primary { background:var(--mint); color:#102322; font-weight:700; padding:12px }
.influence button.primary:hover:not(:disabled) { color:#102322; filter:brightness(1.08) }
section, article { background:#0b141d69; padding:12px; border-radius:10px }
.change { display:flex; flex-wrap:wrap; justify-content:space-between; gap:3px 12px; padding:5px 0; border-top:1px solid var(--line); font-variant-numeric:tabular-nums; font-size:13px }
.change b { color:var(--mint) }
.warn { color:#ffb5a7 }
</style>
