import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { useTranslation } from 'react-i18next'
import { patientsApi } from '../../api/endpoints'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { RiskBadge } from '../../components/ui/Badge'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { formatDateTime } from '../../lib/format'

/** Caregiver home: only patients with an active link AND the patient's consent (enforced by the API). */
export function CarePatientsPage() {
  const { t } = useTranslation()
  const errorText = useErrorText()
  const query = useQuery({
    queryKey: ['care', 'patients'],
    queryFn: () => patientsApi.list({ pageSize: 50 }),
    refetchInterval: 15_000,
  })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.care')}</h1>
      <Card>
        <CardHeader title={t('nav.care')} subtitle="تظهر فقط الحالات التي وافق المريض على متابعتها" />
        {query.isLoading && <div className="card-body"><Skeleton className="h-24" /></div>}
        {query.isError && <ErrorState message={errorText(query.error)} onRetry={() => void query.refetch()} />}
        {query.data && query.data.items.length === 0 && <EmptyState body="لا يوجد مرضى مرتبطون بك حتى الآن، أو لم تتم الموافقة بعد." />}
        {query.data && query.data.items.length > 0 && (
          <ul className="divide-y divide-slate-100">
            {query.data.items.map((patient) => (
              <li key={patient.id}>
                <Link to={`/care/patients/${patient.id}`} className="flex flex-wrap items-center gap-3 px-4 py-3 hover:bg-slate-50">
                  <span className="min-w-0 flex-1 truncate text-sm font-semibold text-slate-900">{patient.fullName}</span>
                  <RiskBadge level={patient.latestRiskLevel} />
                  <span className="text-xs text-slate-500">{formatDateTime(patient.lastMeasurementAt)}</span>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  )
}
