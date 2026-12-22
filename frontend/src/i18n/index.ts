import i18n from 'i18next'
import { initReactI18next } from 'react-i18next'
import ar from './ar.json'

// Arabic is the only shipped language; every visible string goes through t().
void i18n.use(initReactI18next).init({
  resources: { ar: { translation: ar } },
  lng: 'ar',
  fallbackLng: 'ar',
  interpolation: { escapeValue: false },
})

document.documentElement.lang = 'ar'
document.documentElement.dir = 'rtl'

export default i18n
