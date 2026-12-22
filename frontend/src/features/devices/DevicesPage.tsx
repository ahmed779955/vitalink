import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { devicesApi } from '../../api/endpoints'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { StatusBadge } from '../../components/ui/Badge'
import { EmptyState, ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'
import { formatDateTime } from '../../lib/format'

export function DevicesPage() {
  const { t } = useTranslation()
  const errorText = useErrorText()
  const query = useQuery({ queryKey: ['devices'], queryFn: () => devicesApi.list(), refetchInterval: 15_000 })

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.devices')}</h1>
      <Card>
        <CardHeader title={t('nav.devices')} />
        {query.isLoading && <div className="card-body"><Skeleton className="h-24" /></div>}
        {query.isError && <ErrorState message={errorText(query.error)} onRetry={() => void query.refetch()} />}
        {query.data && query.data.length === 0 && <EmptyState />}
        {query.data && query.data.length > 0 && (
          <div className="overflow-x-auto">
            <table className="table-base">
              <thead>
                <tr>
                  <th>الرقم التسلسلي</th>
                  <th>النوع</th>
                  <th>المريض</th>
                  <th>الحالة</th>
                  <th>آخر إشارة</th>
                </tr>
              </thead>
              <tbody>
                {query.data.map((device) => (
                  <tr key={device.id}>
                    <td><Ltr>{device.serialNumber}</Ltr></td>
                    <td className="text-xs">{device.deviceType}</td>
                    <td className="text-xs">{device.patientId ?? '—'}</td>
                    <td><StatusBadge status={device.connectionStatus} /></td>
                    <td className="text-xs text-slate-600">{formatDateTime(device.lastSeenAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Card>
    </div>
  )
}
