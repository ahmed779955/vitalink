import { api } from './client'
import type {
  AlertDetail, AlertListItem, DashboardSummary, DeviceDto, LatestValues, LoginResponse,
  MeasurementItem, MeasurementType, PagedResult, PatientDetail, PatientListItem, RiskRules, Series,
  UnreadCount,
} from './types'

export const authApi = {
  login: async (email: string, password: string) =>
    (await api.post<LoginResponse>('/api/auth/login', { email, password })).data,
  me: async () => (await api.get<{ id: number; fullName: string; email: string; role: string }>('/api/auth/me')).data,
  changePassword: async (currentPassword: string, newPassword: string) =>
    api.post('/api/auth/change-password', { currentPassword, newPassword }),
}

export const dashboardApi = {
  summary: async () => (await api.get<DashboardSummary>('/api/dashboard/summary')).data,
}

export const patientsApi = {
  list: async (params: { search?: string; page?: number; pageSize?: number } = {}) =>
    (await api.get<PagedResult<PatientListItem>>('/api/patients', { params })).data,
  detail: async (id: number) => (await api.get<PatientDetail>(`/api/patients/${id}`)).data,
  latest: async (id: number) => (await api.get<LatestValues>(`/api/patients/${id}/measurements/latest`)).data,
  measurements: async (id: number, params: { from?: string; to?: string; page?: number; pageSize?: number } = {}) =>
    (await api.get<PagedResult<MeasurementItem>>(`/api/patients/${id}/measurements`, { params })).data,
  series: async (id: number, params: { types?: string; from?: string; to?: string; maxPoints?: number }) =>
    (await api.get<Series[]>(`/api/patients/${id}/series`, { params })).data,
  create: async (body: {
    fullName: string; email: string; phoneNumber?: string; dateOfBirth: string; gender: 'Male' | 'Female'
    medicalHistory?: string; baselineConditions?: string
  }) => (await api.post<{ id: number; fullName: string; email: string; temporaryPassword: string }>('/api/patients', body)).data,
}

export const measurementTypesApi = {
  list: async () => (await api.get<MeasurementType[]>('/api/measurement-types')).data,
}

export const alertsApi = {
  list: async (params: {
    status?: string; severity?: string; patientId?: number; from?: string; to?: string
    page?: number; pageSize?: number
  } = {}) => (await api.get<PagedResult<AlertListItem>>('/api/alerts', { params })).data,
  unreadCount: async () => (await api.get<UnreadCount>('/api/alerts/unread-count')).data,
  detail: async (id: string) => (await api.get<AlertDetail>(`/api/alerts/${id}`)).data,
  read: async (id: string) => api.post(`/api/alerts/${id}/read`),
  acknowledge: async (id: string) => api.post(`/api/alerts/${id}/acknowledge`),
  resolve: async (id: string) => api.post(`/api/alerts/${id}/resolve`),
}

export const devicesApi = {
  list: async (patientId?: number) => (await api.get<DeviceDto[]>('/api/devices', { params: { patientId } })).data,
}

export const riskRulesApi = {
  get: async () => (await api.get<RiskRules>('/api/config/risk-rules')).data,
}
