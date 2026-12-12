import { createHash } from 'node:crypto'
import { readFileSync, readdirSync } from 'node:fs'
import { join, relative } from 'node:path'
import { fileURLToPath } from 'node:url'
import { defineConfig } from 'vite'
import { localize } from './localize.mjs'
import vue from '@vitejs/plugin-vue'

const atlas = createHash('sha256')
for (const directory of ['maps', 'flags']) {
  const root = new URL('./public/' + directory + '/', import.meta.url)
  const files = readdirSync(root, { recursive: true, withFileTypes: true })
    .filter(entry => entry.isFile() && (directory !== 'flags' || entry.name.endsWith('.svg')))
    .map(entry => join(entry.parentPath, entry.name)).sort()
  for (const file of files) atlas.update(relative(fileURLToPath(root), file)).update(readFileSync(file))
}

export default defineConfig({
  plugins: [localize, vue()],
  define: { __ATLAS_REVISION__: JSON.stringify(atlas.digest('hex').slice(0, 16)) },
})
