import { writeFileSync } from 'node:fs'

export function writeOpeningProfile(path, profile) {
  const compact = new Set(['currencies', 'territories', 'terrain', 'nuclearPolicies', 'religions'])
  const rows = Object.entries(profile).map(([key, value]) => {
    const body = compact.has(key)
      ? '{\n' + Object.entries(value).map(([id, record]) => '    ' + JSON.stringify(id) + ': ' + JSON.stringify(record)).join(',\n') + '\n  }'
      : JSON.stringify(value, null, 2).replaceAll('\n', '\n  ')
    return '  ' + JSON.stringify(key) + ': ' + body
  })
  writeFileSync(path, '{\n' + rows.join(',\n') + '\n}\n')
}
