// Push messages have no payload. Fetch the private agenda only after sign-in.
self.addEventListener('push', event => {
  const cs = self.navigator.language?.startsWith('cs')
  event.waitUntil(self.registration.showNotification(cs ? 'Kancelář vlády' : 'Government office', {
    body: cs ? 'V kanceláři máte nové rozhodnutí.' : 'A new decision is waiting for you.',
    icon: '/meridian.svg', tag: 'cabinet'
  }))
})
self.addEventListener('notificationclick', event => {
  event.notification.close()
  event.waitUntil(self.clients.matchAll({ type: 'window', includeUncontrolled: true }).then(list => {
    const open = list.find(c => new URL(c.url).origin === self.location.origin)
    if (!open) return self.clients.openWindow('/?cabinet=1')
    open.postMessage({ type: 'cabinet-open' })
    return open.focus()
  }))
})
