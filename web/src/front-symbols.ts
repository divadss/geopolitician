import type { Map as MapLibreMap } from 'maplibre-gl'

// Fixed-size symbols remain legible on relief and on thematic fills.
// The two directions of hatching also distinguish the sides without hue.
export function addControlPatterns(map: MapLibreMap) {
  const size = 32
  if (!map.hasImage('recovery-weave')) {
    const pixels = new ImageData(size, size)
    for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
      const cross = (x + y) % size < 2 || (size + y - x) % size < 2
      pixels.data.set(cross ? [90, 38, 108, 205] : [188, 130, 170, 82], (y * size + x) * 4)
    }
    map.addImage('recovery-weave', pixels, { pixelRatio: 1.5 })
  }
  for (const kind of ['A', 'B', 'gap'] as const) {
    const name = 'control-' + kind
    if (map.hasImage(name)) continue
    const pixels = new ImageData(size, size)
    const stroke = kind === 'A' ? [16, 86, 145] : [174, 56, 20]
    const ground = kind === 'A' ? [105, 179, 218] : [237, 130, 81]
    for (let y = 0; y < size; y++) for (let x = 0; x < size; x++) {
      const offset = (y * size + x) * 4
      if (kind === 'gap') {
        const dot = (x % 16 - 8) ** 2 + (y % 16 - 8) ** 2 <= 5
        pixels.data.set(dot ? [97, 71, 31, 191] : [255, 215, 120, 166], offset)
      } else {
        const d = (size + x + (kind === 'A' ? -y : y)) % size
        pixels.data.set(d <= 4 ? stroke : ground, offset)
        pixels.data[offset + 3] = d < 4 ? 205 : d === 4 ? 140 : 147
      }
    }
    map.addImage(name, pixels, { pixelRatio: 2 })
  }
}

export function addChevron(map: MapLibreMap, color: string) {
  const name = 'travel-' + color
  if (map.hasImage(name)) return
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = 32
  const context = canvas.getContext('2d')
  if (!context) return
  context.lineJoin = context.lineCap = 'round'
  context.beginPath()
  context.moveTo(10, 6)
  context.lineTo(22, 16)
  context.lineTo(10, 26)
  context.lineWidth = 9
  context.strokeStyle = '#fffdf1'
  context.stroke()
  context.lineWidth = 5
  context.strokeStyle = color
  context.stroke()
  map.addImage(name, context.getImageData(0, 0, 32, 32), { pixelRatio: 2 })
}
