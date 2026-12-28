export const patterns = ['bands', 'pales', 'wedge', 'cross', 'diagonal', 'disc'] as const
export type Flag = { pattern: typeof patterns[number]; first: string; second: string; third: string; symbol?: string }
export type Part = { fill: string; d: string }

export function drawFlag(flag: Flag): Part[] {
  const part = (color: string, d: string) => ({ fill: '#' + color, d })
  const a = flag.first, b = flag.second, c = flag.third
  const ground = part(a, 'M0 0H640V480H0Z')
  switch (flag.pattern) {
    case 'bands': return [ground, part(b, 'M0 160H640V320H0Z'), part(c, 'M0 320H640V480H0Z')]
    case 'pales': return [ground, part(b, 'M213 0H427V480H213Z'), part(c, 'M427 0H640V480H427Z')]
    case 'wedge': return [ground, part(b, 'M0 240H640V480H0Z'), part(c, 'M0 0L320 240L0 480Z')]
    case 'cross': return [ground, part(b, 'M154 0H284V175H640V305H284V480H154V305H0V175H154Z'),
      part(c, 'M185 0H253V206H640V274H253V480H185V274H0V206H185Z')]
    case 'diagonal': return [ground, part(b, 'M0 480L640 0V480Z'),
      part(c, 'M0 420L560 0H640V60L80 480H0Z')]
    case 'disc': return [ground, part(b, 'M0 340H640V480H0Z'), part(c, 'M435 192a115 115 0 1 1-230 0a115 115 0 1 1 230 0Z')]
  }
}

// All destinations (map, rankings, inspectors and conflicts) use a shared
// local SVG symbol. Only the six predefined paths and RGB fills enter the DOM.
const svg = 'http://www.w3.org/2000/svg'
let library: SVGSVGElement | undefined
export function flagSymbol(id: string) {
  const parsed = /^civic-1-(bands|pales|wedge|cross|diagonal|disc)-([a-fA-F0-9]{6})-([a-fA-F0-9]{6})-([a-fA-F0-9]{6})$/.exec(id)
  if (!parsed) return ''
  const key = 'flag-' + id
  if (typeof document !== 'undefined' && !document.getElementById(key)) {
    if (!library) {
      library = document.createElementNS(svg, 'svg')
      library.setAttribute('width', '0')
      library.setAttribute('height', '0')
      library.setAttribute('aria-hidden', 'true')
      library.style.position = 'absolute'
      document.body.prepend(library)
    }
    const symbol = document.createElementNS(svg, 'symbol')
    symbol.id = key
    symbol.setAttribute('viewBox', '0 0 640 480')
    for (const part of drawFlag({ pattern: parsed[1] as Flag['pattern'], first: parsed[2]!, second: parsed[3]!, third: parsed[4]! })) {
      const path = document.createElementNS(svg, 'path')
      path.setAttribute('d', part.d)
      path.setAttribute('fill', part.fill)
      symbol.appendChild(path)
    }
    library.appendChild(symbol)
  }
  return '#' + key
}
