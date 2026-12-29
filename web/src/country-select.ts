import type { InjectionKey, ShallowRef } from 'vue'

// The native field remains mounted while either picker is open.
export const countryPickKey: InjectionKey<ShallowRef<HTMLSelectElement | undefined>> = Symbol('countryPick')

export function fieldTitle(select: HTMLSelectElement) {
  const label = select.labels?.[0]
  const caption = label && Array.from(label.childNodes).find(n => !n.contains(select) && n.textContent?.trim())?.textContent
  return select.getAttribute('aria-label') || caption?.trim()
}

export function selectOption(select: HTMLSelectElement, option: HTMLOptionElement) {
  if (!select.isConnected || select.matches(':disabled') || option.matches(':disabled') ||
      option.hidden || select.options[option.index] !== option) return false
  if (!option.selected) {
    select.selectedIndex = option.index
    select.dispatchEvent(new Event('input', { bubbles: true }))
    select.dispatchEvent(new Event('change', { bubbles: true }))
  }
  return true
}
