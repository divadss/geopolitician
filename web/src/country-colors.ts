import { politicalRgb } from './political-palette'
import { countryHue } from './unit-colors'

declare const __COUNTRY_COLORS__: Record<string, string>
export const atlasColors = __COUNTRY_COLORS__
export const additionalColors = new Map([
  ['CAT', '#bf8747'], ['TIB', '#ce9874'], ['QUE', '#6791ba'], ['BAS', '#3e926d'],
  ['COR', '#95739e'], ['FLA', '#c4aa43'], ['ACE', '#b86d67'], ['KRD', '#75a582'],
  ['USE', '#426fa4'], ['CSK', '#9d78a3'],
])

export const earthFills = new Map(additionalColors)
for (const [id, color] of Object.entries(atlasColors)) {
  earthFills.set(id, /^#[0-9a-f]{6}$/i.test(color) ? 'rgb(' + politicalRgb(color).join(',') + ')' : color)
}

export function politicalFill(id: string, palette: ReadonlyMap<string, string> = earthFills) {
  return palette.get(id) ?? 'hsl(' + countryHue(id) + ', 39%, 56%)'
}
