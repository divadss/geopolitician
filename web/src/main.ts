import { createApp } from 'vue'
import { t } from './observer/locale'
import App from './App.vue'
import './styles.css'
import './observer/atlas.css'

const app = createApp(App)
app.config.globalProperties.$t = (v:unknown) => typeof v === 'string' ? t(v) : v
app.mount('#app')
