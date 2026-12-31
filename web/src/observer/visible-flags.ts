import { onUnmounted, ref } from 'vue'

export function useVisibleFlags() {
  // Only request the individual flag files for rows in or near the viewport.
  const visibleFlags = ref(new Set<number>())
  const badges = new IntersectionObserver(items => {
    for (const { target, isIntersecting } of items) {
      if (!target.isConnected) continue
      const index = Number(target.getAttribute('data-row'))
      if (isIntersecting) visibleFlags.value.add(index)
      else visibleFlags.value.delete(index)
    }
  }, { rootMargin: '76px' })
  const vBadge = {
    mounted: (el: SVGElement) => badges.observe(el),
    beforeUnmount(el: SVGElement) {
      badges.unobserve(el)
      visibleFlags.value.delete(Number(el.dataset.row))
    },
  }
  onUnmounted(() => badges.disconnect())
  return { visibleFlags, vBadge }
}
