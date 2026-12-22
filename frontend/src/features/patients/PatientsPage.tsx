import { useState } from 'react'
import { Link } from 'react-router-dom'
import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { Plus, Search } from 'lucide-react'
import { patientsApi } from '../../api/endpoints'
import { Card, CardHeader } from '../../components/ui/Card'
import { Button } from '../../components/ui/Button'
import { RiskBadge, StatusBadge } from '../../components/ui/Badge'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime } from '../../lib/format'
import { useErrorText } from '../../app/useErrorText'

export function PatientsPage() {
  const { t } = useTranslation()
  const errorText = useErrorText()
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)

  const query = useQuery({
    queryKey: ['patients', 'list', search, page],
    queryFn: () => patientsApi.list({ search: search || undefined, page, pageSize: 20 }),
  })

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-xl font-bold text-slate-900">{t('nav.patients')}</h1>
        <Link to="/patients/new">
          <Button>
            <Plus size={16} aria-hidden />
            إضافة مريض
          </Button>
        </Link>
      </div>

      <Card>
        <CardHeader
          title={t('common.search')}
          action={
            <div className="flex items-center gap-2">
              <Search size={16} className="text-slate-400" aria-hidden />
              <input
                className="field h-9 py-1"
                placeholder="الاسم أو البريد الإلكتروني"
                value={search}
                onChange={(event) => {
                  setSearch(event.target.value)
                  setPage(1)
                }}
              />
            </div>
          }
        />
        {query.isLoading && (
          <div className="card-body flex flex-col gap-2">
            {Array.from({ length: 5 }).map((_, index) => (
              <Skeleton key={index} className="h-10" />
            ))}
          </div>
        )}
        {query.isError && <ErrorState message={errorText(query.error)} onRetry={() => void query.refetch()} />}
        {query.data && query.data.items.length === 0 && <EmptyState />}
        {query.data && query.data.items.length > 0 && (
          <>
            <div className="overflow-x-auto">
              <table className="table-base">
                <thead>
                  <tr>
                    <th>الاسم</th>
                    <th>العمر / النوع</th>
                    <th>المخاطر</th>
                    <th>تنبيهات مفتوحة</th>
                    <th>الجهاز</th>
                    <th>آخر قراءة</th>
                  </tr>
                </thead>
                <tbody>
                  {query.data.items.map((patient) => (
                    <tr key={patient.id} className="hover:bg-slate-50">
                      <td>
                        <Link className="font-semibold text-primary-700 hover:underline" to={`/patients/${patient.id}`}>
                          {patient.fullName}
                        </Link>
                      </td>
                      <td>
                        <Ltr>{patient.age}</Ltr> / {patient.gender === 'Male' ? 'ذكر' : 'أنثى'}
                      </td>
                      <td>
                        <RiskBadge level={patient.latestRiskLevel} />
                      </td>
                      <td>
                        <Ltr>{patient.openAlertsCount}</Ltr>
                      </td>
                      <td>{patient.deviceStatus ? <StatusBadge status={patient.deviceStatus} /> : '—'}</td>
                      <td className="whitespace-nowrap text-xs text-slate-600">{formatDateTime(patient.lastMeasurementAt)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="flex items-center justify-between px-4 py-3 text-sm">
              <span className="text-slate-500">
                <Ltr>{query.data.totalCount}</Ltr> مريض
              </span>
              <div className="flex gap-2">
                <Button size="sm" variant="secondary" disabled={page <= 1} onClick={() => setPage((value) => value - 1)}>
                  السابق
                </Button>
                <Button
                  size="sm"
                  variant="secondary"
                  disabled={page * query.data.pageSize >= query.data.totalCount}
                  onClick={() => setPage((value) => value + 1)}
                >
                  التالي
                </Button>
              </div>
            </div>
          </>
        )}
      </Card>
    </div>
  )
}
