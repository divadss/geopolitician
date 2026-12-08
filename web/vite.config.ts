import { createHash } from 'node:crypto'
import { readFileSync, readdirSync } from 'node:fs'
import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

const maps = new URL('./public/maps/', import.meta.url)
const atlas = createHash('sha256')
for (const name of readdirSync(maps).sort()) {
  atlas.update(name).update(readFileSync(new URL(name, maps)))
}

export default defineConfig({
  plugins: [vue()],
  define: { __ATLAS_REVISION__: JSON.stringify(atlas.digest('hex').slice(0, 16)) },
})
