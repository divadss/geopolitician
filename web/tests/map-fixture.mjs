// Panel tests still render the map, but do not need the live overlay feeds.
export const useBasemapOnly = page => page.addInitScript(() => {
  for (const layer of ['showMilitary', 'showConflicts', 'showBattles']) {
    localStorage.setItem('worldsim.' + layer, 'false')
  }
})
