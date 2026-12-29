// Shared by the atlas generator, the MapLibre fill and territorial changes.
export const tint = '#eee5ce'
export const colorWeight = 0.46

export function politicalRgb(hex: string) {
  return [1, 3, 5].map(i => Math.round(parseInt(hex.slice(i, i + 2), 16) * colorWeight +
    parseInt(tint.slice(i, i + 2), 16) * (1 - colorWeight)))
}
