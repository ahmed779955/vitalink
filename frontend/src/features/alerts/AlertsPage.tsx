import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { alertsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { RiskBadge, StatusBadge } from '../../components/ui/Badge'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime } from '../../lib/format'

/** Alerts center. `scope="me"` is the patient/caregiver view: the API already limits what they see. */
export function AlertsPage({ scope = 'all' }: { scope?: 'all' | 'me' }) {
  const { t } = useTranslation()
  const { user } = useAuth()
  const errorText = useErrorText()
  const [status, setStatus] = useState('')
  const [severity, setSeverity] = useState('')

  const query = useQuery({
    queryKey: ['alerts', 'list', scope, status, severity],
    queryFn: () => alertsApi.list({ status: status || undefined, severity: severity || undefined, pageSize: 50 }),
    refetchInterval: 10_000,
  })

  const detailBase = user?.role === 'Doctor' ? '/alerts' : scope === 'me' ? '/me/alerts' : '/care/alerts'

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.alerts')}</h1>
      <Card>
        <CardHeader
          title={t('nav.alerts')}
          action={
            <div className="flex flex-wrap gap-2">
              <select className="field h-9 w-auto py-1 text-sm" value={status} onChange={(event) => setStatus(event.target.value)}>
                <option value="">كل الحالات</option>
                <option value="Active">نشط</option>
                <option value="Acknowledged">تم الاستلام</option>
                <option value="Resolved">تمت المعالجة</option>
                <option value="AutoClosed">أُغلق تلقائياً</option>
              </select>
              <select className="field h-9 w-auto py-1 text-sm" value={severity} onChange={(event) => setSeverity(event.target.value)}>
                <option value="">كل الدرجات</option>
                <option value="Critical">حرج</option>
                <option value="Warning">تحذير</option>
              </select>
            </div>
          }
        />
        {query.isLoading && (
          <div className="card-body flex flex-col gap-2">
            {Array.from({ length: 4 }).map((_, index) => (
              <Skeleton key={index} className="h-12" />
            ))}
          </div>
        )}
        {query.isError && <ErrorState message={errorText(query.error)} onRetry={() => void query.refetch()} />}
        {query.data && query.data.items.length === 0 && <EmptyState />}
        {query.data && query.data.items.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {query.data.items.map((alert) => (
              <li key={alert.alertId}>
                <Link
                  to={`${detailBase}/${alert.alertId}`}
                  className="flex flex-wrap items-center gap-3 px-4 py-3 hover:bg-slate-50"
                >
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-sm font-semibold text-slate-900">
                      {alert.patientName} · <Ltr>{alert.alertType}</Ltr>
                    </p>
                    <p className="text-xs text-slate-500">
                      {formatDateTime(alert.openedAt)} · <Ltr>{alert.occurrenceCount}</Ltr> مرة
                    </p>
                  </div>
                  <RiskBadge level={alert.severity === 'Critical' ? 'Critical' : 'Warning'} />
                  <StatusBadge status={alert.status} />
                  {!alert.isRead && <span className="h-2 w-2 rounded-full bg-primary-600" aria-label="غير مقروء" />}
                </Link>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  )
}
