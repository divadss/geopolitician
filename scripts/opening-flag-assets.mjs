import { createHash } from 'node:crypto'
import { readFileSync } from 'node:fs'

export function flagSpriteDocument(symbols, historical = []) {
  // The Vatican artwork contains editor attributes in the Vectornator namespace.
  const root = '<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" xmlns:vectornator="http://vectornator.io">'
  const variants = historical.length ? ['<!-- Historical opening variants -->', ...historical] : []
  return [root, ...symbols, ...variants, '</svg>', ''].join('\n')
}

export function readFlagSymbols(contents) {
  const found = [...contents.replaceAll('\r\n', '\n').matchAll(/<symbol id="flag-([^"]+)"[^>]*>[\s\S]*?<\/symbol>/g)]
  const symbols = new Map(found.map(match => [match[1], match[0]]))
  if (symbols.size !== found.length) throw new Error('Duplicate local flag identifier.')
  return symbols
}

export function sanitizeFlag(contents, id) {
  const svg = contents.replace(/<\?xml[\s\S]*?\?>|<!--[\s\S]*?-->|<!DOCTYPE svg (?:SYSTEM|PUBLIC) [^<>\[\]]+>/g, '').trim()
  const match = svg.match(/^<svg\b([^>]*)>([\s\S]*)<\/svg>$/)
  const allowed = new Set(['g', 'path', 'rect', 'circle', 'ellipse', 'polygon', 'polyline', 'line',
    'defs', 'use', 'clipPath', 'mask', 'linearGradient', 'radialGradient', 'stop', 'marker', 'title', 'desc'])
  const resourceReferences = [...svg.matchAll(/\b(?:href|src)\s*=\s*(["'])(.*?)\1|url\(\s*(.*?)\s*\)/gi)]
  if (!match || [...match[2].matchAll(/<\/?([\w:-]+)/g)].some(item => !allowed.has(item[1])) ||
    /<!|\bon\w+\s*=|\bstyle\s*=.*(?:expression|@import)/i.test(svg) ||
    resourceReferences.some(reference => !/^#[\w:.-]+$/.test((reference[2] ?? reference[3]).replace(/^['"]|['"]$/g, ''))))
    throw new Error('Unsupported or active SVG content in ' + id)
  const attribute = name => match[1].match(new RegExp('(?:^|\\s)' + name + '=["\']([^"\']+)["\']'))?.[1]
  const dimensions = attribute('viewBox')?.trim().split(/\s+/).map(Number) ??
    [0, 0, Number(attribute('width')?.replace(/px$/, '')), Number(attribute('height')?.replace(/px$/, ''))]
  if (dimensions.length !== 4 || !dimensions.every(Number.isFinite) || dimensions[2] <= 0 || dimensions[3] <= 0)
    throw new Error('Historical flag dimensions missing for ' + id)
  const content = match[2].replaceAll('\r\n', '\n').replace(/[ \t]+(?=\n)/g, '')
    .replace(/\bid=["']([^"']+)["']/g, 'id="' + id + '-$1"')
    .replace(/(url\(\s*["']?#|href=["']#)([\w:.-]+)/g, '$1' + id + '-$2')
  const presentation = ['fill', 'fill-rule', 'fill-opacity', 'stroke', 'stroke-width', 'stroke-linecap', 'stroke-linejoin',
    'stroke-miterlimit', 'stroke-opacity', 'clip-rule', 'opacity'].flatMap(name => {
    const value = attribute(name)
    return value && /^[#a-z0-9.()% -]+$/i.test(value) ? [name + '="' + value + '"'] : []
  })
  return '<symbol id="flag-' + id + '" viewBox="' + dimensions.join(' ') + '">' +
    (presentation.length ? '<g ' + presentation.join(' ') + '>' + content + '</g>' : content) + '</symbol>'
}

export function applyTerritorialFlags(profile, manifestPath, spritePath) {
  const { flags, catalogFlags = {}, withoutOfficialFlag = {} } = JSON.parse(readFileSync(manifestPath, 'utf8'))
  const symbols = readFlagSymbols(readFileSync(spritePath, 'utf8'))
  const openingYear = Number(profile.date.slice(0, 4))
  for (const [region, flag] of Object.entries(flags)) {
    const territory = profile.territories[region]
    const id = region.toLowerCase()
    const svg = symbols.get(id)
    if (!territory?.sovereign || !svg || flag.verifiedYear > openingYear || flag.from && flag.from > profile.date ||
      flag.until && flag.until <= profile.date || flag.status && flag.status !== 'Documented flag in use')
      throw new Error('Invalid opening regional flag for ' + region)
    territory.flag = id
    territory.flagStatus = flag.status ?? 'Verified regional flag'
    territory.flagSprite = 'territorial'
    territory.flagVerifiedYear = flag.verifiedYear
    territory.flagHash = createHash('sha256').update(svg).digest('hex')
    territory.flagSource = 'https://commons.wikimedia.org/wiki/File:' + encodeURIComponent(flag.file.replaceAll(' ', '_'))
    territory.flagEvidence = flag.evidence
    if (flag.from) territory.flagValidFrom = flag.from
    if (flag.until) territory.flagHistoricalUntil = flag.until
  }
  for (const [region, evidence] of Object.entries(withoutOfficialFlag)) {
    const territory = profile.territories[region]
    if (!territory?.sovereign || territory.flag || flags[region])
      throw new Error('Invalid regional flag absence for ' + region)
    territory.flagStatus = 'No separate official flag'
    territory.flagEvidence = evidence
  }
  for (const [region, design] of Object.entries(catalogFlags)) {
    const territory = profile.territories[region]
    if (!territory?.sovereign || territory.flag !== design.id || territory.flagSprite || design.from > profile.date)
      throw new Error('Invalid regional flag evidence for ' + region)
    territory.flagStatus = 'Documented regional design'
    territory.flagEvidence = design.evidence
    territory.flagValidFrom = design.from
  }
  applyCzechFlagHistory(profile)
}

// Keep the textual evidence separate from the licensed map artwork.
export function applyCzechFlagHistory(profile) {
  const file = new URL('../data/research/inbox/m3-flags/cze-regional-flags-chronology-2000-2004/packet.json', import.meta.url)
  const { records, sources } = JSON.parse(readFileSync(file, 'utf8'))
  const openings = records.filter(r => r.metric === 'flags.opening-status' && r.period.start === profile.date)
  if (new Set(openings.map(r => r.subject.id)).size !== 14) throw new Error('Missing opening Czech flag profiles')
  for (const { subject } of openings) {
    const region = profile.territories[subject.id]
    const change = records.find(r => r.subject.id === subject.id && r.status === 'documented' &&
      ['flags.city-flag-described', 'flags.formal-grant-reported-date', 'flags.regional-flag-grant-date'].includes(r.metric))
    const prague = subject.id === 'CZ-10'
    const evidence = sources.find(s => s.id === (prague ? 'fotw-prague-2000' : 'fotw-' + subject.id.toLowerCase()))
    if (region?.sovereign !== 'CZE' || !change || change.period.start <= profile.date || !evidence ||
      !change.citations.some(c => c.source_id === evidence.id)) throw new Error('Invalid regional flag evidence for ' + subject.id)
    region.flagStatus = prague ? 'Municipal flag, yellow and red (estimated)' : 'No separate regional flag (estimated)'
    region.flagEvidence = evidence.url
    region.regionalFlagChange = {
      on: change.period.start,
      status: prague ? 'Municipal flag, yellow and red' :
        change.metric === 'flags.formal-grant-reported-date' ? 'Regional flag reported in use' : 'Regional flag granted'
    }
  }
}
