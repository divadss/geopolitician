import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { readCsv } from './data-csv.mjs'

const [input] = process.argv.slice(2)
if (!input) throw new Error('Provide the directory containing the REIGN exports and the historical leader list.')

const readJson = path => JSON.parse(readFileSync(path, 'utf8'))
const csv = file => readCsv(join(input, file))
const write = (file, value) => writeFileSync(file, JSON.stringify(value, null, 2) + '\n')
const scenario = readJson('data/scenarios/00-world.json')
const calendarsPath = 'data/catalogs/competitive-calendars.json'
const calendars = readJson(calendarsPath)
const catalog = readJson('data/catalogs/leadership-overrides-2000.json')
const codelist = csv('countrycode.csv').filter(row => row.iso3c)
const byId = Object.fromEntries(codelist.map(row => [row.iso3c, row]))
const reignSource = 'https://oefdatascience.github.io/REIGN.github.io/menu/reign_current.html'
const etadSource = 'https://doi.org/10.1016/j.electstud.2025.102964'
const neldaSource = 'https://nelda.co/'
const namesSource = 'https://en.wikipedia.org/wiki/List_of_state_leaders_in_the_2000s'
const openingYear = Number(scenario.start.slice(0, 4))
const titleCase = title => title.charAt(0).toUpperCase() + title.slice(1)
const normalize = text => text.normalize('NFKD').toLowerCase().replace(/\p{M}/gu, '').replace(/[^\p{L}\d]+/gu, ' ').trim()

function fromHtml(html) {
  return html.replace(/<[^>]*>/g, '').replace(/&(?:nbsp|#160);/g, ' ')
    .replace(/&amp;/g, '&').replace(/&quot;/g, '"').replace(/&#39;/g, "'").trim()
}

function readBiographies() {
  const html = readFileSync(join(input, 'leaders-2000.html'), 'utf8')
  const sections = html.split(/<ul[^>]*><li[^>]*><span class="flagicon"[^>]*>/).slice(1)
  const records = new Map()
  for (const section of sections) {
    const header = section.match(/<\/span>\s*(?:<b>)?\s*(<a[^>]*>[^<]+<\/a>)/)?.[1]
    if (!header) continue
    const name = normalize(fromHtml(header))
    const offices = [...section.matchAll(/<li[^>]*>([\s\S]*?)<\/li>/g)].flatMap(([, item]) => {
      const match = fromHtml(item).match(/^(.+?),\s+([^()]+?)\s*\((\d{4})(?:[–-](\d{4}|present))?\)/u)
      if (!match) return []
      const [, holder, office, first, last] = match
      return [{ holder, title: titleCase(office), first: Number(first), last: last === 'present' ? Infinity : Number(last ?? first) }]
    })
    if (offices.length) records.set(name, offices)
  }
  return records
}

function date(year, month, day = 1) {
  return [String(year), String(month).padStart(2, '0'), String(day).padStart(2, '0')].join('-')
}

const biographies = readBiographies()
const leaders = Object.groupBy(csv('leaders.csv'), row => row.ccode)
const elections = Object.groupBy(csv('elections.csv').filter(row =>
  row.type === 'L' && row.direct === 'Y' && row.event?.startsWith('Vote') && /\d/.test(row.elec_day ?? '')), row => row.ccode)
const legislativeEvents = Object.groupBy(csv('etad.csv').filter(row =>
  row.etype2 === 'legislative' && row.held_date && row.etype3 !== 'upper house'), row => row.iso3)
const neldaElections = Object.groupBy(readCsv(join(input, 'nelda.tsv'), '\t').filter(row =>
  row.types === 'Legislative/Parliamentary' && /-L1$/.test(row.electionid ?? '') && /^[01]\d[0-3]\d$/.test(row.mmdd ?? '')),
row => row.ccode)
const legislatureOverrides = catalog.legislatures
const leadership = {}

function officesFor(country, code) {
  const aliases = [catalog.wikiNames[country.id], country.name, code?.['country.name.en'], code?.['iso.name.en']].filter(Boolean)
  for (const alias of aliases) {
    const offices = biographies.get(normalize(alias))
    if (offices) return offices
  }
  return []
}

function openingOffice(country, records, code) {
  if (catalog.opening[country.id]) {
    const [title, holder, inOfficeSince, source] = catalog.opening[country.id]
    return { title, holder, inOfficeSince, source }
  }

  const rows = leaders[code?.cown ?? code?.gwn] ?? []
  const active = rows.filter(row => row.syear && row.smonth && date(row.syear, row.smonth, Number(row.sdate) || 1) <= scenario.start)
    .sort((a, b) => date(b.syear, b.smonth, Number(b.sdate) || 1).localeCompare(date(a.syear, a.smonth, Number(a.sdate) || 1)))
    .find(row => !row.eyear || date(row.eyear, row.emonth ?? 12, 31) >= scenario.start)
  const spanning = records.filter(record => record.first < openingYear && record.last >= openingYear)
  const name = active && normalize(active.leader)
  const match = name && spanning.find(record => (' ' + normalize(record.holder) + ' ').includes(' ' + name + ' '))
  const parliamentary = country.electionLaw?.formsGovernment ?? calendars.schedules[calendars.legislatures[country.id]?.schedule]?.formsGovernment
  const headOfGovernment = spanning.find(record => /prime minister|chancellor|premier|taoiseach/i.test(record.title))
  const reference = match || (parliamentary ? headOfGovernment : undefined) || spanning[0]
  if (!reference && !active) return undefined

  return {
    title: reference?.title ?? 'National leader',
    holder: reference?.holder ?? active.leader,
    inOfficeSince: match ? date(active.syear, active.smonth, Number(active.sdate) || 1)
      : reference ? date(reference.first, 1) : date(active.syear, active.smonth, Number(active.sdate) || 1),
    source: match || !reference ? reignSource : namesSource,
  }
}

function fictionalNames(countryId, records, opening) {
  const people = [...new Set([opening.holder, ...records.map(record => record.holder)])]
    .filter(name => /^[\p{L}\p{M} .’'-]+$/u.test(name))
  const known = new Set(people.map(normalize))
  const words = people.filter(name => name.trim().includes(' ')).map(name => name.trim().split(/\s+/))
  const names = new Set(catalog.fictionalNames[countryId] ?? [])
  for (let offset = 1; offset < words.length && names.size < 12; offset++) {
    for (let index = 0; index < words.length && names.size < 12; index++) {
      const first = words[index]
      const last = words[(index + offset) % words.length].at(-1)
      if (first.at(-1) === last) continue
      const name = [...first.slice(0, -1), last].join(' ')
      if (!known.has(normalize(name))) names.add(name)
    }
  }
  return [...names]
}

function legislature(country, code) {
  if (country.electionLaw || country.regime !== 'Electoral autocracy') return
  const override = legislatureOverrides[country.id]
  if (override) {
    calendars.legislatures[country.id] = override
    return
  }
  const source = calendars.legislatures[country.id]?.electionSource
  if (source && ![reignSource, etadSource, neldaSource].includes(source)) return
  const codeNumber = code?.cown ?? code?.gwn
  const history = legislativeEvents[country.id] ?? []
  const alternatives = [
    { source: etadSource, dates: history.map(row => row.held_date) },
    { source: neldaSource, dates: (neldaElections[codeNumber] ?? []).map(row =>
      date(row.year, row.mmdd.slice(0, 2), row.mmdd.slice(2))) },
    { source: reignSource, dates: (elections[codeNumber] ?? []).map(row => date(row.elec_year, row.elec_month, row.elec_day)) },
  ]
  for (const { source: electionSource, dates } of alternatives) {
    const polls = [...new Set(dates)].sort()
    const previousPoll = polls.filter(poll => poll < scenario.start).at(-1)
    const firstPoll = polls.find(poll => poll > scenario.start && poll < '2007-01-01')
    if (!previousPoll || !firstPoll) continue

    const reported = Number(history.find(row => row.held_date === firstPoll)?.termlength)
    const sourcedTerm = Number.isInteger(reported) && reported >= 2 && reported <= 7
    const anchors = [previousPoll, ...polls.filter(poll => poll >= firstPoll && poll < '2015-01-01')].slice(0, 4)
    const intervals = anchors.slice(1)
      .map((poll, index) => Math.round((Date.parse(poll) - Date.parse(anchors[index])) / 31_556_952_000))
      .filter(years => years >= 3 && years <= 5).sort()
    const years = sourcedTerm ? reported : intervals[Math.floor(intervals.length / 2)] ?? 4
    const formsGovernment = catalog.cabinetCountries.includes(country.id)
    const schedule = (formsGovernment ? 'cabinet-' : 'legislative-') + years + (sourcedTerm ? '' : '-estimate')
    calendars.schedules[schedule] ??= { termYears: years, formsGovernment, ...(sourcedTerm ? {} : { termIsEstimated: true }) }
    calendars.legislatures[country.id] = {
      schedule, chamber: catalog.chambers[country.id] ?? 'Legislature',
      previousPoll, firstPoll, electionSource, ...(sourcedTerm ? { termSource: etadSource } : {}),
    }
    return
  }
}

let incomplete = 0
for (const country of scenario.countries) {
  const code = byId[country.id]
  const records = officesFor(country, code)
  const opening = openingOffice(country, records, code)
  legislature(country, code)
  if (!opening) {
    console.error(country.id + ' ' + country.name + ' has no opening office')
    incomplete++
    continue
  }
  const names = fictionalNames(country.id, records, opening)
  if (names.length < 2) {
    console.error(country.id + ' ' + country.name + ' needs fictional names for ' + opening.holder)
    incomplete++
  }
  leadership[country.id] = { opening, fictionalNames: names }
  if (catalog.appointments?.[country.id]) leadership[country.id].appointments = catalog.appointments[country.id]
  if (catalog.separateOffices.includes(country.id)) leadership[country.id].separateOffice = true
  if (/prime minister|chancellor|premier|taoiseach/i.test(opening.title)) leadership[country.id].changesWithCabinet = true
}

if (incomplete > 0) process.exitCode = 1
calendars.leadershipFile = 'leadership-2000.json'
calendars.legislatures = Object.fromEntries(Object.entries(calendars.legislatures).sort(([a], [b]) => a.localeCompare(b)))
write(calendarsPath, calendars)
write('data/catalogs/leadership-2000.json', leadership)
