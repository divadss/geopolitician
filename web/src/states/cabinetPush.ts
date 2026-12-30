import { request } from '../api'
import type { Cabinet } from './model'

export async function registerCabinet(world: string, cabinet: Cabinet, enabled: boolean) {
  if (!('serviceWorker' in navigator) || !('PushManager' in window) || !cabinet.clock) return false
  const path = '/' + encodeURIComponent(world) + '/states/push'
  await navigator.serviceWorker.register('/cabinet-worker.js')
  const worker = await navigator.serviceWorker.ready
  const manager = worker.pushManager
  let subscription = await manager.getSubscription()
  if (enabled && !subscription) {
    const { publicKey } = await request<{ publicKey: string }>(path + '-key')
    subscription = await manager.subscribe({ userVisibleOnly: true, applicationServerKey: publicKey })
  }
  if (!subscription) return false
  await request(path, {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ enabled, endpoint: subscription.endpoint, branch: cabinet.clock.branchId,
      country: cabinet.state.id, mandate: cabinet.office.leader.mandate }),
  })
  if (!enabled) await subscription.unsubscribe()
  return enabled
}
