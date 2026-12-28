import { ref } from 'vue'

// Views keep these formatters across language changes. Read the language
// when formatting, including when a component passes .format as a callback.
export const language = ref('en')

// A panel can be mounted hundreds of times. Share its formatter by option
// values, and construct each locale only when it is actually used.
function sharedFormat<Options extends object, Value>(
  create: (locale: string, options: Options) => { format(value: Value): string },
) {
  const formats = new Map<string, { format(value: Value): string }>()
  return (options: Options, english: string) => {
    const key = english + JSON.stringify(options, Object.keys(options).sort())
    let shared = formats.get(key)
    if (!shared) {
      let cs: ReturnType<typeof create> | undefined
      let en: ReturnType<typeof create> | undefined
      shared = { format: (value: Value) => language.value === 'cs'
        ? (cs ??= create('cs-CZ', options)).format(value)
        : (en ??= create(english, options)).format(value) }
      formats.set(key, shared)
    }
    return shared
  }
}
const numbers = sharedFormat<Intl.NumberFormatOptions, number | bigint>((locale, options) => new Intl.NumberFormat(locale, options))
const dates = sharedFormat<Intl.DateTimeFormatOptions, Date | number>((locale, options) => new Intl.DateTimeFormat(locale, options))
export function numberFormat(options: Intl.NumberFormatOptions = {}) {
  return numbers(options, 'en')
}
export function dateFormat(options: Intl.DateTimeFormatOptions, english = 'en-GB') {
  return dates(options, english)
}

const months = dateFormat({ month:'long', year:'numeric', timeZone:'UTC' })
export function periodLabel(month: string) {
  return months.format(new Date(month.slice(0,7) + '-01T00:00:00Z'))
}

const durations = {
  day: numberFormat({style:'unit', unit:'day', unitDisplay:'long', maximumFractionDigits:2}),
  month: numberFormat({style:'unit', unit:'month', unitDisplay:'long'}),
  year: numberFormat({style:'unit', unit:'year', unitDisplay:'long'}),
}

export function durationLabel(value: number, unit: keyof typeof durations) {
  return durations[unit].format(value)
}

export const percentLabel = numberFormat({style:'percent', maximumFractionDigits:2}).format

const regularPercent = numberFormat({ style: 'percent', maximumFractionDigits: 1 }).format
const smallPercent = numberFormat({ style: 'percent', maximumSignificantDigits: 1 }).format

// Keep the sign of a small surplus or deficit without rendering "-0%".
export function fiscalPercent(value: number) {
  const size = Math.abs(value)
  if (size < 1e-9) return regularPercent(0)
  return size < .0005 ? smallPercent(value) : regularPercent(value)
}

// Keep even a very small reported foothold distinct from full control.
export function controlPercent(share: number) {
  if (share > 1e-9 && share < .0001) return '< ' + percentLabel(.0001)
  if (share > .9999 && share < 1 - 1e-9) return '> ' + percentLabel(.9999)
  return percentLabel(share)
}
