import { useTranslation } from 'react-i18next'
import { errorCodeOf } from '../api/client'

/** Turns an API error into an Arabic message using the errors.<CODE> namespace. */
export function useErrorText() {
  const { t } = useTranslation()
  return (error: unknown) => {
    const code = errorCodeOf(error)
    const key = `errors.${code}`
    const text = t(key)
    return text === key ? t('common.errorBody') : text
  }
}
