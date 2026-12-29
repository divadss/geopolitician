import { defineAsyncComponent, h, type AsyncComponentLoader, type Component } from 'vue'
import { t } from '../observer/locale'

// The public profile, the one-off wizard and the private desk have
// different audiences. Loading one should not fetch the other two.
export function stateView<T extends Component>(loader: AsyncComponentLoader<T>) {
  return defineAsyncComponent<T>({
    loader,
    loadingComponent: () => h('p', { class: 'state-note', role: 'status' }, t('Loading…')),
    errorComponent: () => h('p', { class: 'state-error', role: 'alert' }, t('Could not load this view. Close and reopen the panel.')),
  })
}
