import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { alertsApi, patientsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { ErrorState, Skeleton } from '../../components/ui/States'
import { StatusBadge, RiskBadge } from '../../components/ui/Badge'
import { formatDateTime } from '../../lib/format'
import { VitalsCards } from '../patients/VitalsCards'

/** Patient portal home: own latest vitals in plain language plus the newest alerts. */
export function MyVitalsPage() {
  const { t } = useTranslation()
  const { user } = useAuth()
  const errorText = useErrorText()
  const patientId = user?.id ?? 0

  const latest = useQuery({
    queryKey: ['me', 'latest'],
    queryFn: () => patientsApi.latest(patientId),
    refetchInterval: 10_000,
    enabled: patientId > 0,
  })
  const alerts = useQuery({
    queryKey: ['me', 'alerts'],
    queryFn: () => alertsApi.list({ pageSize: 5 }),
    refetchInterval: 10_000,
    enabled: patientId > 0,
  })

  if (latest.isError) return <ErrorState message={errorText(latest.error)} onRetry={() => void latest.refetch()} />

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.myVitals')}</h1>
      {latest.isLoading ? <Skeleton className="h-40" /> : <VitalsCards latest={latest.data} />}

      <Card>
        <CardHeader
          title={t('nav.myAlerts')}
          action={
            <Link to="/me/alerts" className="text-sm font-semibold text-primary-700 hover:underline">
              {t('nav.myAlerts')}
            </Link>
          }
        />
        {alerts.data && alerts.data.items.length === 0 && (
          <p className="card-body text-sm text-slate-500">لا توجد تنبيهات.</p>
        )}
        {alerts.data && alerts.data.items.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {alerts.data.items.map((alert) => (
              <li key={alert.alertId} className="flex flex-wrap items-center gap-3 px-4 py-3 text-sm">
                <span className="font-semibold">{alert.alertType}</span>
                <RiskBadge level={alert.severity === 'Critical' ? 'Critical' : 'Warning'} />
                <StatusBadge status={alert.status} />
                <span className="ms-auto text-xs text-slate-500">{formatDateTime(alert.openedAt)}</span>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  )
}
