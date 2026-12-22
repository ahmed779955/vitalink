import { useTranslation } from 'react-i18next'
import { Clock } from 'lucide-react'
import type { LatestValues } from '../../api/types'
import { Card } from '../../components/ui/Card'
import { EmptyState } from '../../components/ui/States'
import { RiskBadge } from '../../components/ui/Badge'
import { Ltr } from '../../components/Ltr'
import { formatDateTime, isStale } from '../../lib/format'

/** Latest reading per vital type. Medical values stay LTR inside the RTL layout. */
export function VitalsCards({ latest }: { latest?: LatestValues }) {
  const { t } = useTranslation()
  if (!latest || latest.values.length === 0) return <EmptyState />

  const stale = isStale(latest.measuredAtUtc)

  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap items-center gap-3 text-xs text-slate-600">
        <span className="inline-flex items-center gap-1">
          <Clock size={14} aria-hidden />
          {formatDateTime(latest.measuredAtUtc)}
        </span>
        {stale && (
          <span className="rounded-full bg-amber-50 px-2 py-0.5 font-semibold text-risk-warning">
            قراءة قديمة (أكثر من 5 دقائق)
          </span>
        )}
        <RiskBadge level={latest.latestRiskLevel} />
      </div>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
        {latest.values.map((value) => (
          <Card key={value.type} className="card-body">
            <p className="text-xs font-semibold text-slate-500">{t(`vitals.${value.type}`, value.type)}</p>
            <p className="mt-1 text-2xl font-bold text-slate-900">
              <Ltr>
                {value.value} <span className="text-sm font-semibold text-slate-500">{value.unit}</span>
              </Ltr>
            </p>
          </Card>
        ))}
      </div>
    </div>
  )
}
