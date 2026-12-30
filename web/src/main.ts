import { createApp } from 'vue'
import { t, loadLanguage } from './observer/locale'
import App from './App.vue'
import './styles.css'
import './observer/atlas.css'
import './territory.css'
import './edition.css'
import './folio.css'

const app = createApp(App)
app.config.globalProperties.$t = (v:unknown) => typeof v === 'string' ? t(v) : v
void Promise.resolve(loadLanguage()).then(() => app.mount('#app'))
