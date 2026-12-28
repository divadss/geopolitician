import { worldFrame } from '../src/map-scale.ts'

// Panel tests still render the map, but do not need the live overlay feeds.
export const useBasemapOnly = page => page.addInitScript(() => {
  for (const layer of ['showMilitary', 'showConflicts', 'showBattles']) {
    localStorage.setItem('worldsim.' + layer, 'false')
  }
})

export const mercatorY = degrees => -Math.asinh(Math.tan(degrees * Math.PI / 180)) / (2 * Math.PI)

export function projectWorldPoint([longitude, latitude], { x, y, width, height }) {
  const north = mercatorY(worldFrame.north)
  const south = mercatorY(worldFrame.south)
  const inset = 2 * worldFrame.padding
  const scale = Math.min((width - inset) / ((worldFrame.east - worldFrame.west) / 360), (height - inset) / (south - north))
  return {
    x: x + width / 2 + longitude / 360 * scale,
    y: y + height / 2 + (mercatorY(latitude) - (north + south) / 2) * scale,
  }
}
