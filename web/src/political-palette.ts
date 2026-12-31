// Shared by the atlas generator, the MapLibre fill and territorial changes.
export const tint = '#eee5ce'
export const colorWeight = 0.44

// Keys are atlas inks, not political IDs. Keep all adjacent land fills separated
// after blending with the paper. The adjacency regression checks shared edges.
export const inkAdjustments: Record<string,string> = {
  '#1b2ab1': '#1a24ba',
  '#1b75b1': '#1a7ed8',
  '#1bb175': '#1ec466',
  '#2020d5': '#101010',
  '#207ad5': '#207ce4',
  '#208dd5': '#1474d4',
  '#209fd5': '#20bcd4',
  '#20d556': '#1ed256',
  '#284da4': '#204498',
  '#285aa4': '#2050a4',
  '#2898a4': '#20a4b0',
  '#28a45a': '#249c6a',
  '#391bb1': '#5c14e0',
  '#3a5492': '#441498',
  '#3cd1e2': '#42d8d8',
  '#3ce27e': '#38ec74',
  '#4ce23c': '#50ec38',
  '#5f6de7': '#7250ec',
  '#5fe7e7': '#baf6e2',
  '#6628a4': '#68148c',
  '#6820d5': '#6814d4',
  '#6d5fe7': '#8050ec',
  '#7f28a4': '#882ea6',
  '#80923a': '#80bc38',
  '#84b11b': '#74d00c',
  '#923a3a': '#881a2e',
  '#925d3a': '#925f3a',
  '#926f3a': '#92562e',
  '#98db6b': '#98e074',
  '#9f3ce2': '#a42ce0',
  '#b0e23c': '#b2f050',
  '#b11b48': '#e40e4a',
  '#b12a1b': '#b1281b',
  '#b15fe7': '#ce42f6',
  '#bee75f': '#ceec60',
  '#c3d520': '#a4ec14',
  '#c6d34a': '#a4ec50',
  '#cb7cc3': '#c8b0c8',
  '#cc5fe7': '#ce60e2',
  '#d3584a': '#ec6024',
  '#d52020': '#c81414',
  '#d520d5': '#c410f6',
  '#d53220': '#d73620',
  '#d54420': '#d42c20',
  '#d55620': '#d04e22',
  '#d58d20': '#d2b020',
  '#e23c4c': '#e02c50',
  '#e23cc1': '#d82ece',
  '#e23ce2': '#e242ec',
  '#e27e3c': '#e2a61a',
  '#e28f3c': '#e0b212',
  '#e29f3c': '#e2b024',
  '#e75fcc': '#ec60ec',
  '#e75fe7': '#e256f6',
  '#e7a35f': '#ecb838',
  '#e7cc5f': '#ece050',
  '#e7e75f': '#ecec68',
}

export function politicalRgb(hex: string) {
  hex=inkAdjustments[hex]??hex
  return [1, 3, 5].map(i => Math.round(parseInt(hex.slice(i, i + 2), 16) * colorWeight +
    parseInt(tint.slice(i, i + 2), 16) * (1 - colorWeight)))
}
