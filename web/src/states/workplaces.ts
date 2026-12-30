import { tx } from './catalog'
import { label } from './standing'

export function sector(id: string) {
  switch (id) {
    case 'public': return tx('Public employees', 'Veřejní zaměstnanci')
    case 'industry': return tx('Production', 'Výroba')
    case 'transport': return tx('Transport', 'Doprava')
    case 'services': return tx('Services', 'Služby')
    default: return label(id)
  }
}
export function settlement(id: string) {
  switch (id) {
    case 'raise': return tx('Total pay rise, %', 'Celkový růst mezd, %')
    case 'levy': return tx('Contribution cut, pp', 'Snížení odvodů, p. b.')
    case 'leave': return tx('Extra paid days off', 'Dny dovolené navíc')
    case 'hours': return tx('Shorter hours, %', 'Zkrácení pracovní doby, %')
    case 'none': return tx('None', 'Žádný')
    default: return label(id)
  }
}
