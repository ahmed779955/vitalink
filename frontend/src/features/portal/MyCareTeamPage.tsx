import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { patientsApi } from '../../api/endpoints'
import { useAuth } from '../../app/auth'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { ErrorState, Skeleton } from '../../components/ui/States'
import { Ltr } from '../../components/Ltr'

export function MyCareTeamPage() {
  const { t } = useTranslation()
  const { user } = useAuth()
  const errorText = useErrorText()
  const patientId = user?.id ?? 0

  const detail = useQuery({ queryKey: ['me', 'detail'], queryFn: () => patientsApi.detail(patientId), enabled: patientId > 0 })

  if (detail.isLoading) return <Skeleton className="h-40" />
  if (detail.isError || !detail.data) return <ErrorState message={errorText(detail.error)} onRetry={() => void detail.refetch()} />

  const patient = detail.data

  return (
    <div className="flex flex-col gap-4">
      <h1 className="text-xl font-bold text-slate-900">{t('nav.careTeam')}</h1>

      <Card>
        <CardHeader title="الأطباء" />
        <ul className="divide-y divide-slate-100">
          {patient.careTeam.filter((member) => member.kind === 'Doctor').map((member) => (
            <li key={member.assignmentId} className="flex items-center gap-2 px-4 py-2 text-sm">
              {member.fullName}
              {member.isResponsible && (
                <span className="rounded-full bg-primary-50 px-2 py-0.5 text-xs font-semibold text-primary-800">
                  طبيب مسؤول
                </span>
              )}
            </li>
          ))}
        </ul>
      </Card>

      <Card>
        <CardHeader
          title="مقدمو الرعاية"
          subtitle="لا يرى مقدم الرعاية بياناتك إلا بعد موافقتك، ولا يرى التاريخ المرضي أبداً."
        />
        {patient.careTeam.filter((member) => member.kind === 'Caregiver').length === 0 ? (
          <p className="card-body text-sm text-slate-500">لا يوجد مقدمو رعاية مرتبطون.</p>
        ) : (
          <ul className="divide-y divide-slate-100">
            {patient.careTeam.filter((member) => member.kind === 'Caregiver').map((member) => (
              <li key={member.assignmentId} className="flex flex-wrap items-center gap-2 px-4 py-2 text-sm">
                {member.fullName}
                <span className="text-xs text-slate-500">
                  {member.linkStatus === 'pending' ? 'بانتظار موافقتك' : 'مرتبط وموافق عليه'}
                </span>
              </li>
            ))}
          </ul>
        )}
      </Card>

      <Card>
        <CardHeader title="جهات الاتصال في الطوارئ" />
        <ul className="divide-y divide-slate-100">
          {patient.emergencyContacts.map((contact) => (
            <li key={contact.id} className="px-4 py-2 text-sm">
              {contact.fullName} ({contact.relationship}) · <Ltr>{contact.phoneNumber}</Ltr>
            </li>
          ))}
        </ul>
      </Card>
    </div>
  )
}
