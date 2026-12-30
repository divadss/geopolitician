import { createApp } from 'vue'
import { t, loadLanguage } from './observer/locale'
import App from './App.vue'
import './styles.css'
import './observer/atlas.css'
import './territory.css'
import './edition.css'
import './folio.css'
import './press.css'

// The cabinet worker handles notifications only. World and user data always stay online.
if ('serviceWorker' in navigator && window.isSecureContext)
  window.addEventListener('load',()=>{void navigator.serviceWorker.register('/cabinet-worker.js').catch(()=>undefined)},{once:true})

const app = createApp(App)
app.config.globalProperties.$t = (v:unknown) => typeof v === 'string' ? t(v) : v
void Promise.resolve(loadLanguage()).then(() => app.mount('#app'))
