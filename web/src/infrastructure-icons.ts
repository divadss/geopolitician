import type { InfrastructureKind } from './api'
import type { ExpressionSpecification } from 'maplibre-gl'

// Keep DOM targets and MapLibre sprites on the same continuous zoom curve.
export function siteScale(zoom: number) {
  return Math.max(.55, Math.min(1.35, 1 + (zoom - 8) * .1))
}
export const siteSize: ExpressionSpecification = ['interpolate', ['linear'], ['zoom'], 3.5, siteScale(3.5), 11.5, siteScale(11.5)]

export type SiteKind = InfrastructureKind | 'base' | 'joint'
type SiteUse = 'infrastructure' | 'civil' | 'military' | 'shared'

// Paths share a 24 px coordinate system. The halo follows the ink so the
// underlying terrain remains visible inside and around each symbol.
const paths: Record<SiteKind, { path: string; solid?: boolean }> = {
  airport: {
    path: 'M12 2.5Q13.4 2.5 13.4 6V9L21 13V15L13.4 12.8 13 17.7 16 19.7V21L12 20 8 21V19.7L11 17.7 10.6 12.8 3 15V13L10.6 9V6Q10.6 2.5 12 2.5Z',
    solid: true,
  },
  port: { path: 'M12 7V20M8 10H16M4 13Q5 19 12 20Q19 19 20 13M4 13L7 15M20 13L17 15M12 3a2 2 0 1 1 0 4a2 2 0 1 1 0-4' },
  rail: { path: 'M8 16L5 20M16 16L19 20M7 19H17M8 4H16Q18 4 18 6V14Q18 16 16 16H8Q6 16 6 14V6Q6 4 8 4ZM6 10H18M9 13H9.5M14.5 13H15' },
  canal: { path: 'M4 6H20M4 18H20M7 6V18M17 6V18M4 12H7M17 12H20M10 10L14 12 10 14' },
  base: { path: 'M4 19V6H7V9H10V6H14V9H17V6H20V19H14V15Q12 12 10 15V19Z', solid: true },
  joint: { path: 'M12 3L14.7 9 21 9.7 16.3 14 17.6 20.5 12 17.2 6.4 20.5 7.7 14 3 9.7 9.3 9Z', solid: true },
}

const palette = {
  infrastructure: ['#192e42', '#edf6fa'],
  civil: ['#0c403c', '#acffe3'],
  shared: ['#0c403c', '#acffe3'],
  military: ['#38291f', '#ffe4a3'],
} as const

export function infrastructureIcon(kind: SiteKind, use: SiteUse = 'infrastructure', restricted = false) {
  const icon = document.createElement('canvas')
  icon.width = icon.height = 48
  const ctx = icon.getContext('2d')!
  const [ink, halo] = palette[use]
  const { path, solid } = paths[kind]
  const shape = new Path2D(path)
  ctx.scale(2, 2)
  ctx.lineJoin = ctx.lineCap = 'round'
  ctx.strokeStyle = halo
  ctx.lineWidth = solid ? 2.7 : 4.6
  ctx.stroke(shape)
  ctx.strokeStyle = ctx.fillStyle = ink
  ctx.lineWidth = 2
  if (solid) ctx.fill(shape)
  else ctx.stroke(shape)

  if (use === 'shared') {
    const diamond = new Path2D('M19 15L23 19 19 23 15 19Z')
    ctx.strokeStyle = palette.military[0]
    ctx.fillStyle = palette.military[1]
    ctx.stroke(diamond)
    ctx.fill(diamond)
  }
  if (restricted) {
    ctx.fillStyle = '#ffac66'
    ctx.strokeStyle = '#43221a'
    ctx.lineWidth = 1.5
    ctx.beginPath()
    ctx.arc(18.5, 5.5, 4.5, 0, Math.PI * 2)
    ctx.fill()
    ctx.stroke()
    ctx.stroke(new Path2D('M18.5 3V5.8M18.5 8h0'))
  }
  return icon
}

// Reuse a single raster per variant for the layer key and DOM markers.
const images = new Map<string, string>()
export function siteImage(kind: SiteKind, use: SiteUse, restricted = false) {
  const key = [kind, use, restricted].join('-')
  let url = images.get(key)
  if (!url) {
    url = infrastructureIcon(kind, use, restricted).toDataURL()
    images.set(key, url)
  }
  return url
}
