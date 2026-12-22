import { useTranslation } from 'react-i18next'
import { Info } from 'lucide-react'

/** The permanent academic / unreviewed-thresholds notice (docs/06). */
export function NoticeBanner({ compact = false }: { compact?: boolean }) {
  const { t } = useTranslation()
  return (
    <p
      className={`flex items-start gap-2 rounded-lg border border-amber-200 bg-amber-50 px-3 py-2 text-xs text-amber-900 ${
        compact ? '' : 'mb-4'}
      }`}
      role="note"
    >
      <Info size={16} className="mt-0.5 shrink-0" aria-hidden />
      <span>{t('common.notice')}</span>
    </p>
  )
}
