// Use the original political hue, before the atlas mixes it with paper.
// Cap luminance so white unit codes remain legible on bright flags.
export function countryHue(id: string) {
  return [...id].reduce((value, ch) => (value * 37 + ch.charCodeAt(0)) % 360, 0)
}

export function unitInk(id: string, color?: string) {
  if (!color || !/^#[0-9a-f]{6}$/i.test(color)) return 'hsl(' + countryHue(id) + ', 39%, 29%)'
  const rgb = [1, 3, 5].map(i => parseInt(color.slice(i, i + 2), 16))
  const linear = rgb.map(n => n <= 10 ? n / 3294.6 : ((n / 255 + .055) / 1.055) ** 2.4)
  const light = .2126 * linear[0]! + .7152 * linear[1]! + .0722 * linear[2]!
  const scale = light > .17 ? Math.sqrt(.17 / light) : 1
  return '#' + rgb.map(n => Math.round(n * scale).toString(16).padStart(2, '0')).join('')
}
