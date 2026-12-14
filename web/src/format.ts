import { ref } from 'vue'

// Views keep these formatters across language changes. Read the language
// when formatting, including when a component passes .format as a callback.
export const language = ref('en')

export function numberFormat(options: Intl.NumberFormatOptions = {}) {
  const en = new Intl.NumberFormat('en', options)
  const cs = new Intl.NumberFormat('cs-CZ', options)
  return { format: (value: number | bigint) => (language.value === 'cs' ? cs : en).format(value) }
}

export function dateFormat(options: Intl.DateTimeFormatOptions) {
  const en = new Intl.DateTimeFormat('en-GB', options)
  const cs = new Intl.DateTimeFormat('cs-CZ', options)
  return { format: (date: Date | number) => (language.value === 'cs' ? cs : en).format(date) }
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
