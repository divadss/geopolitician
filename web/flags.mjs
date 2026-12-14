import { mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'

export const sprites = ['catalog', 'territorial', 'successors']

export function* flagFiles(spriteName) {
  const sprite = readFileSync(new URL('./public/flags/' + spriteName + '.svg', import.meta.url), 'utf8')
  const root = sprite.slice(0, sprite.indexOf('>') + 1)
  const ids = new Set()
  for (const [symbol, id] of sprite.matchAll(/<symbol id="flag-([\w-]+)"[\s\S]*?<\/symbol>/g)) {
    if (ids.has(id)) throw Error('Duplicate flag ' + id)
    ids.add(id)
    for (const [, ref] of symbol.matchAll(/(?:href="|url\()#([\w:.-]+)/g)) {
      if (!symbol.includes('id="' + ref + '"')) throw Error('External reference in flag ' + id)
    }
    // Keep the symbol for <use> and give the map a standalone, rasterizable image.
    const svg = root.slice(0, -1) + ' width="64" height="48" viewBox="0 0 640 480">'
    yield [id + '.svg', svg + '\n' + symbol + '\n<use href="#flag-' + id + '"/>\n</svg>\n']
  }
  if (!ids.size || ids.size !== sprite.split('<symbol ').length - 1) throw Error('Incomplete flag catalog')
}

export function buildFlags(folder) {
  for (const sprite of sprites) {
    mkdirSync(join(folder, sprite), { recursive: true })
    for (const [name, content] of flagFiles(sprite)) writeFileSync(join(folder, sprite, name), content)
  }
}
