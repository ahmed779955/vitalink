// DTOs mirror the backend contract in docs/05. No `any` anywhere in this file.
export type Role = 'Doctor' | 'Patient' | 'Caregiver'
export type RiskLevel = 'Normal' | 'Warning' | 'Critical' | 'Unknown'
export type AlertStatus = 'Active' | 'Acknowledged' | 'Resolved' | 'Cancelled' | 'AutoClosed'
export type AlertSeverity = 'Warning' | 'Critical'

export interface AuthUser {
  id: number
  fullName: string
  email: string
  role: Role
  patientId: number | null
}

export interface LoginResponse {
  accessToken: string
  expiresAtUtc: string
  user: AuthUser
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface ProblemDetails {
  title?: string
  status?: number
  errorCode?: string
  errors?: Record<string, string[]>
}

export interface PatientListItem {
  id: number
  fullName: string
  age: number
  gender: 'Male' | 'Female'
  latestRiskLevel: string | null
  openAlertsCount: number
  deviceStatus: string | null
  lastMeasurementAt: string | null
}

export interface CareTeamMember {
  userId: number
  fullName: string
  kind: string
  isResponsible: boolean
  linkStatus: string
  consentAt: string | null
  canReceiveCriticalAlerts: boolean | null
  assignmentId: number
}

export interface EmergencyContact {
  id: number
  fullName: string
  relationship: string
  phoneNumber: string
}

export interface DeviceDto {
  id: number
  serialNumber: string
  deviceType: string
  model: string | null
  patientId: number | null
  connectionStatus: string
  lastSeenAt: string | null
}

export interface PatientDetail {
  id: number
  fullName: string
  email: string
  phoneNumber: string | null
  age: number
  gender: 'Male' | 'Female'
  dateOfBirth: string
  medicalHistory: string | null
  baselineConditions: string | null
  isActive: boolean
  createdAt: string
  devices: DeviceDto[]
  careTeam: CareTeamMember[]
  emergencyContacts: EmergencyContact[]
}

export interface MeasurementValue {
  type: string
  value: number
  unit: string
}

export interface LatestValues {
  measuredAtUtc: string | null
  latestRiskLevel: string | null
  values: MeasurementValue[]
}

export interface MeasurementItem {
  measurementId: number
  measuredAtUtc: string
  source: string
  values: MeasurementValue[]
  riskLevel: string | null
}

export interface SeriesPoint {
  t: string
  v: number
}

export interface Series {
  type: string
  unit: string
  points: SeriesPoint[]
}

export interface AlertListItem {
  alertId: string
  patientId: number
  patientName: string
  alertType: string
  severity: AlertSeverity
  status: AlertStatus
  message: string
  occurrenceCount: number
  openedAt: string
  lastSeenAt: string
  acknowledgedByMe: boolean
  isRead: boolean
}

export interface AlertRecipient {
  userId: number
  fullName: string
  role: Role
  notifiedAt: string
  readAt: string | null
  acknowledgedAt: string | null
}

export interface AlertAssessment {
  assessmentId: number
  source: 'RuleBased' | 'AiModel'
  modelVersion: string
  riskLevel: string
  riskScore: number | null
  confidenceScore: number | null
  explanation: string | null
  qualityFlag: boolean
  isReanalysis: boolean
  assessedAt: string
}

export interface AlertCommand {
  commandId: string
  deviceId: number
  commandType: string
  status: string
  createdAt: string
  expiresAt: string
  completedAt: string | null
  statusDetail: string | null
}

export interface AlertDetail extends AlertListItem {
  triggerKind: string
  resolvedAt: string | null
  resolvedByUserId: number | null
  triggerAssessment: AlertAssessment | null
  lastAssessment: AlertAssessment | null
  recipients: AlertRecipient[]
  hardwareCommands: AlertCommand[]
}

export interface UnreadCount {
  unreadCount: number
  openCount: number
}

export interface DashboardSummary {
  patientsCount: number
  activeAlerts: { critical: number; warning: number }
  devices: { online: number; offline: number; total: number }
  patientsByRisk: { normal: number; warning: number; critical: number; unknown: number }
  recentAlerts: AlertListItem[]
  lastMeasurementAt: string | null
}

export interface MeasurementType {
  code: string
  displayName: string
  unit: string
}

export interface RiskRule {
  code: string
  type: string
  warningBelow: number | null
  warningAbove: number | null
  criticalBelow: number | null
  criticalAbove: number | null
}

export interface RiskRules {
  reviewStatus: string
  rules: RiskRule[]
}
