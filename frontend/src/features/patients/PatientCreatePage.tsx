import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { useForm } from 'react-hook-form'
import { zodResolver } from '@hookform/resolvers/zod'
import { z } from 'zod'
import { useTranslation } from 'react-i18next'
import { patientsApi } from '../../api/endpoints'
import { useErrorText } from '../../app/useErrorText'
import { Card, CardHeader } from '../../components/ui/Card'
import { Button } from '../../components/ui/Button'
import { Ltr } from '../../components/Ltr'

const schema = z.object({
  fullName: z.string().min(3, 'الاسم مطلوب'),
  email: z.string().email('صيغة البريد الإلكتروني غير صحيحة'),
  phoneNumber: z.string().optional(),
  dateOfBirth: z.string().min(1, 'تاريخ الميلاد مطلوب'),
  gender: z.enum(['Male', 'Female']),
  medicalHistory: z.string().optional(),
  baselineConditions: z.string().optional(),
})

type FormValues = z.infer<typeof schema>

export function PatientCreatePage() {
  const { t } = useTranslation()
  const errorText = useErrorText()
  const navigate = useNavigate()
  const [created, setCreated] = useState<{ id: number; temporaryPassword: string; email: string } | null>(null)
  const [serverError, setServerError] = useState<string | null>(null)

  const {
    register,
    handleSubmit,
    formState: { errors, isSubmitting },
  } = useForm<FormValues>({ resolver: zodResolver(schema), defaultValues: { gender: 'Male' } })

  const onSubmit = handleSubmit(async (values) => {
    setServerError(null)
    try {
      const response = await patientsApi.create({
        fullName: values.fullName,
        email: values.email,
        phoneNumber: values.phoneNumber || undefined,
        dateOfBirth: values.dateOfBirth,
        gender: values.gender,
        medicalHistory: values.medicalHistory || undefined,
        baselineConditions: values.baselineConditions || undefined,
      })
      setCreated({ id: response.id, temporaryPassword: response.temporaryPassword, email: response.email })
    } catch (error) {
      setServerError(errorText(error))
    }
  })

  if (created) {
    return (
      <Card className="mx-auto max-w-xl">
        <CardHeader title="تم إنشاء المريض" />
        <div className="card-body flex flex-col gap-3">
          <p className="text-sm text-slate-700">
            كلمة المرور المؤقتة تظهر مرة واحدة فقط. سلّمها للمريض ليغيّرها عند أول دخول.
          </p>
          <p className="rounded-lg bg-slate-50 p-3 text-center text-lg font-bold">
            <Ltr>{created.temporaryPassword}</Ltr>
          </p>
          <p className="text-xs text-slate-500">
            البريد: <Ltr>{created.email}</Ltr>
          </p>
          <div className="flex flex-wrap gap-2">
            <Button onClick={() => navigate(`/patients/${created.id}`)}>فتح ملف المريض</Button>
            <Button variant="secondary" onClick={() => void navigator.clipboard?.writeText(created.temporaryPassword)}>
              نسخ كلمة المرور
            </Button>
          </div>
        </div>
      </Card>
    )
  }

  return (
    <Card className="mx-auto max-w-2xl">
      <CardHeader title="إضافة مريض" subtitle="كل البيانات في هذا النظام تجريبية" />
      <form className="card-body grid gap-4 sm:grid-cols-2" onSubmit={onSubmit} noValidate>
        <div className="sm:col-span-2">
          <label className="label" htmlFor="fullName">الاسم بالكامل</label>
          <input id="fullName" className="field" {...register('fullName')} />
          {errors.fullName && <p className="mt-1 text-xs text-risk-critical">{errors.fullName.message}</p>}
        </div>
        <div>
          <label className="label" htmlFor="email">البريد الإلكتروني</label>
          <input id="email" dir="ltr" className="field" {...register('email')} />
          {errors.email && <p className="mt-1 text-xs text-risk-critical">{errors.email.message}</p>}
        </div>
        <div>
          <label className="label" htmlFor="phoneNumber">رقم الهاتف (اختياري)</label>
          <input id="phoneNumber" dir="ltr" className="field" {...register('phoneNumber')} />
        </div>
        <div>
          <label className="label" htmlFor="dateOfBirth">تاريخ الميلاد</label>
          <input id="dateOfBirth" type="date" dir="ltr" className="field" {...register('dateOfBirth')} />
          {errors.dateOfBirth && <p className="mt-1 text-xs text-risk-critical">{errors.dateOfBirth.message}</p>}
        </div>
        <div>
          <label className="label" htmlFor="gender">النوع</label>
          <select id="gender" className="field" {...register('gender')}>
            <option value="Male">ذكر</option>
            <option value="Female">أنثى</option>
          </select>
        </div>
        <div className="sm:col-span-2">
          <label className="label" htmlFor="medicalHistory">التاريخ المرضي (اختياري)</label>
          <textarea id="medicalHistory" className="field" rows={2} {...register('medicalHistory')} />
        </div>
        <div className="sm:col-span-2">
          <label className="label" htmlFor="baselineConditions">الحالة الأساسية (اختياري)</label>
          <textarea id="baselineConditions" className="field" rows={2} {...register('baselineConditions')} />
        </div>
        {serverError && (
          <p className="sm:col-span-2 rounded-lg bg-red-50 px-3 py-2 text-sm text-risk-critical" role="alert">
            {serverError}
          </p>
        )}
        <div className="sm:col-span-2 flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={() => navigate('/patients')}>
            {t('common.cancel')}
          </Button>
          <Button type="submit" disabled={isSubmitting}>
            {isSubmitting ? t('common.loading') : t('common.save')}
          </Button>
        </div>
      </form>
    </Card>
  )
}
