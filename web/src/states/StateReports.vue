<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { t } from '../observer/locale'
import { problem, stateApi, type State } from './model'
import type { Flag } from './flags'
import { explain } from './messages'
import StateFlag from './StateFlag.vue'

type Issue = { ticket: string; stateId: string; name: string; flag: Flag; subject: string; reason: string }
const props = defineProps<{ world: string; branch: string; state?: State; mode: 'reports' | 'submit' | 'appeal' }>()
const emit = defineEmits<{ close: []; updated: [] }>()
const reasons: Record<string, string> = { offensive: 'Abusive or hateful content', impersonation: 'Impersonation',
  private: 'Personal information', appeal: 'Request to restore' }
const appeal = props.mode === 'appeal'
const review = props.mode === 'reports'
const available = computed(() => {
  const options = []
  if (props.state?.nameHidden === appeal) options.push('name')
  if (props.state?.flagHidden === appeal) options.push('flag')
  return options
})
const subject = ref(available.value[0] ?? '')
const reason = ref(appeal ? 'appeal' : 'offensive')
const popup = ref<HTMLDialogElement>()
const queue = shallowRef<Issue[]>([])
const pending = ref(false)
const complete = ref(false)
const error = ref('')
const lifetime = new AbortController()

async function load() {
  pending.value = true
  error.value = ''
  try {
    const data = await stateApi<{ branch: string; reports: Issue[] }>(props.world, 'reports', undefined, lifetime.signal)
    if (data.branch !== props.branch) { emit('close'); return }
    queue.value = data.reports
  } catch (e) { error.value = problem(e) }
  finally { pending.value = false }
}
async function submit() {
  if (pending.value || !props.state || !available.value.includes(subject.value)) return
  pending.value = true
  error.value = ''
  try {
    await stateApi(props.world, 'report', { branch: props.branch, stateId: props.state.id, subject: subject.value, reason: reason.value })
    complete.value = true
  } catch (e) { error.value = problem(e) }
  finally { pending.value = false }
}
async function decide(issue: Issue, decision: string) {
  if (pending.value) return
  pending.value = true
  error.value = ''
  try {
    await stateApi(props.world, 'review', { branch: props.branch, ticket: issue.ticket, decision })
    emit('updated')
    await load()
  } catch (e) { error.value = problem(e) }
  finally { pending.value = false }
}
onMounted(() => { popup.value?.showModal(); if (review) void load() })
onUnmounted(() => lifetime.abort())
</script>

<template>
  <dialog ref="popup" class="state-reports" aria-labelledby="report-title" @keydown.stop @close="emit('close')">
    <div class="state-row">
      <h3 id="report-title">{{ review ? 'Reported identities' : appeal ? 'Request a review' : 'Report name or flag' }}</h3>
      <button type="button" class="state-close" aria-label="Close" @click="popup?.close()">×</button>
    </div>
    <p v-if="error" class="state-error" role="alert">{{ explain(error) }}</p>
    <template v-if="review">
      <button type="button" class="state-text" :disabled="pending" @click="load">Refresh</button>
      <p v-if="!queue.length && !pending && !error">No pending reports.</p>
      <article v-for="r in queue" :key="r.ticket" class="state-file">
        <div class="state-signature">
          <StateFlag :flag="r.flag" />
          <div><b v-text="r.name" /><small>{{ r.stateId }}</small></div>
        </div>
        <p>{{ r.subject === 'name' ? 'State name' : 'National flag' }} · {{ reasons[r.reason] }}</p>
        <div class="state-actions">
          <button type="button" :disabled="pending" @click="decide(r, 'dismiss')">Dismiss report</button>
          <button v-if="r.reason === 'appeal'" type="button" :disabled="pending" @click="decide(r, 'restore')">Restore original</button>
          <button v-else type="button" :disabled="pending" @click="decide(r, 'hide')">Use neutral replacement</button>
        </div>
      </article>
    </template>
    <p v-else-if="complete" role="status">Submitted for review.</p>
    <form v-else-if="state" @submit.prevent="submit">
      <p v-text="state.name" />
      <p v-if="appeal">An administrator will review the original design. The state and your career continue during review.</p>
      <div class="state-fields">
        <label>{{ appeal ? 'Restore' : 'Report' }}
          <select v-model="subject" required>
            <option v-for="value in available" :key="value" :value="value">{{ value === 'name' ? 'State name' : 'National flag' }}</option>
          </select>
        </label>
        <label v-if="!appeal">Reason
          <select v-model="reason" required>
            <option v-for="id in ['offensive', 'impersonation', 'private']" :key="id" :value="id">{{ t(reasons[id]!) }}</option>
          </select>
        </label>
      </div>
      <div class="state-actions">
        <button type="submit" class="primary" :disabled="pending || !available.includes(subject)">Submit for review</button>
      </div>
    </form>
  </dialog>
</template>

<style scoped>
.state-reports { width:min(550px,96vw); max-width:100vw; max-height:90dvh; padding:12px var(--state-pad); font-size:1em }
.state-reports > .state-row:first-child { margin-top:0 }
.state-reports > .state-row:first-child .state-close { padding:1px 9px }
</style>
