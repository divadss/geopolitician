// Event artwork is identical in the layer key, DOM buttons and MapLibre sprites.
const artwork = {
  battle: ['#c03732', 'M6.4 6.4l2.8.8 6.4 7.3 2 2.4m-3.8.2 3.2-3.2M17.6 6.4l-2.8.8-6.4 7.3-2 2.4m3.8.2L7 13.9'],
  petition: ['#b6dadd', 'M7 5h8l2 2v12H7zM10 9h4m-4 3h4m-4 3h2'],
  assembly: ['#a8d59e', 'M10 9a2 2 0 1 0 4 0a2 2 0 1 0-4 0M8 17v-1a4 3 0 0 1 8 0v1M6 9v1m-2 5q0-2 2-2m12-4v1m2 5q0-2-2-2'],
  strike: ['#f4d18c', 'M9 7v10m6-10v10'],
  disorder: ['#f09c89', 'M12 5l7 13H5zM12 10v3m0 2.5h0'],
  notice: ['#c4b8ef', 'M6 7h12v8h-6l-4 3v-3H6zM9 11h6'],
} as const
export type EventKind = keyof typeof artwork
const canvases = new Map<EventKind, HTMLCanvasElement>()
const images = new Map<EventKind, string>()

export function eventIcon(kind: EventKind) {
  const cached = canvases.get(kind)
  if (cached) return cached
  const [color, path] = artwork[kind]
  const canvas = document.createElement('canvas')
  canvas.width = canvas.height = 72
  const ctx = canvas.getContext('2d')!
  ctx.scale(3, 3)
  ctx.lineJoin = ctx.lineCap = 'round'
  ctx.fillStyle = color
  ctx.strokeStyle = '#172831'
  ctx.lineWidth = 1.6
  if (kind === 'battle') {
    const burst = new Path2D('M12 1.5l3 2.8 4.5-.1.1 4.5 2.9 3.3-2.9 3.3-.1 4.5-4.5-.1-3 2.8-3-2.8-4.5.1-.1-4.5L1.5 12l2.9-3.3.1-4.5 4.5.1Z')
    ctx.lineWidth = 2.8
    ctx.stroke(burst)
    ctx.lineWidth = 1.25
    ctx.strokeStyle = '#ffe4c5'
    ctx.fill(burst)
    ctx.stroke(burst)
    ctx.strokeStyle = '#fff8ec'
  } else {
    ctx.arc(12, 12, 11, 0, Math.PI * 2)
    ctx.fill()
    ctx.stroke()
  }
  ctx.lineWidth = kind === 'strike' ? 3.4 : 1.8
  ctx.stroke(new Path2D(path))
  canvases.set(kind, canvas)
  return canvas
}

export function eventImage(kind: EventKind) {
  let url = images.get(kind)
  if (!url) {
    url = eventIcon(kind).toDataURL()
    images.set(kind, url)
  }
  return url
}
