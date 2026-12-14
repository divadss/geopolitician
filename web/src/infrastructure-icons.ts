import type { InfrastructureKind } from './api'

const symbols: Record<InfrastructureKind, { color: string; path: string }> = {
  airport: { color: '#b7ddf5', path: 'M12 4v15 M5 13l7-5 7 5 M9 18l3-2 3 2' },
  port: { color: '#a9e4dc', path: 'M12 7v12 M9 10h6 M5 13v2c0 3 3 4 7 4s7-1 7-4v-2 M5 13l3 2 M19 13l-3 2 M12 4a1.5 1.5 0 1 1 0 3a1.5 1.5 0 1 1 0-3' },
  rail: { color: '#ecd5fa', path: 'M8 16l-2 4 M16 16l2 4 M8 18h8 M8 5h8a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V7a2 2 0 0 1 2-2z M6 10h12 M9 13h.5 M14.5 13h.5' },
  canal: { color: '#c4e6d3', path: 'M5 7h14 M5 17h14 M9 7v10 M15 7v10 M11 12h2' },
}

export function infrastructureIcon(kind: InfrastructureKind, badge = false) {
  const icon = document.createElement('canvas')
  icon.width = 48
  icon.height = 48
  icon.setAttribute('aria-hidden', 'true')
  const context = icon.getContext('2d')
  if (!context) return icon

  const symbol = symbols[kind]
  context.scale(2, 2)
  if (badge) {
    context.beginPath()
    context.arc(12, 12, 11.5, 0, Math.PI * 2)
    context.fillStyle = '#182b36'
    context.fill()
    context.strokeStyle = '#c0d0d388'
    context.stroke()
    context.translate(2, 2)
    context.scale(20 / 24, 20 / 24)
  }
  context.lineWidth = 1.3
  context.lineJoin = 'round'
  context.lineCap = 'round'
  context.strokeStyle = symbol.color
  context.stroke(new Path2D(symbol.path))
  return icon
}
