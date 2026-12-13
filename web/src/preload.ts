import { prefs, slowConnection } from './observer/preferences'

let timer: number | undefined
export function cancelPreload() {
  window.clearTimeout(timer)
}
export function preload(load: () => Promise<unknown>) {
  cancelPreload()
  if (prefs.saver || slowConnection() || document.hidden) return
  timer = window.setTimeout(() => {
    if (!document.hidden && !prefs.saver) void load().catch(() => { /* Retry on navigation. */ })
  }, 120)
}
