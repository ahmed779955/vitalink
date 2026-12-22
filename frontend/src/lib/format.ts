// Dates/times are shown in Africa/Cairo with Western digits (0-9) so clinical values
// stay unambiguous, as the frontend spec requires.
const dateTimeFormatter = new Intl.DateTimeFormat('ar-EG', {
  numberingSystem: 'latn', timeZone: 'Africa/Cairo', dateStyle: 'short', timeStyle: 'short',
})
const dateFormatter = new Intl.DateTimeFormat('ar-EG', {
  numberingSystem: 'latn', timeZone: 'Africa/Cairo', dateStyle: 'medium',
})
const timeFormatter = new Intl.DateTimeFormat('ar-EG', {
  numberingSystem: 'latn', timeZone: 'Africa/Cairo', timeStyle: 'short',
})

export function formatDateTime(value?: string | null): string {
  if (!value) return '—'
  return dateTimeFormatter.format(new Date(value))
}

export function formatDate(value?: string | null): string {
  if (!value) return '—'
  return dateFormatter.format(new Date(value))
}

export function formatTime(value?: string | null): string {
  if (!value) return '—'
  return timeFormatter.format(new Date(value))
}

export function formatNumber(value: number | null | undefined, digits = 0): string {
  if (value === null || value === undefined || Number.isNaN(value)) return '—'
  return value.toLocaleString('en-US', { minimumFractionDigits: digits, maximumFractionDigits: digits })
}

export type RelativeParts = { unit: 'now' | 'minutes' | 'hours' | 'days'; count: number }

export function relativeParts(value?: string | null): RelativeParts | null {
  if (!value) return null
  const diffMs = Date.now() - new Date(value).getTime()
  if (Number.isNaN(diffMs)) return null
  const minutes = Math.floor(diffMs / 60000)
  if (minutes < 1) return { unit: 'now', count: 0 }
  if (minutes < 60) return { unit: 'minutes', count: minutes }
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return { unit: 'hours', count: hours }
  return { unit: 'days', count: Math.floor(hours / 24) }
}

export function ageFromDateOfBirth(dateOfBirth?: string | null): number | null {
  if (!dateOfBirth) return null
  const dob = new Date(dateOfBirth)
  if (Number.isNaN(dob.getTime())) return null
  const now = new Date()
  let age = now.getFullYear() - dob.getFullYear()
  const beforeBirthday =
    now.getMonth() < dob.getMonth() || (now.getMonth() === dob.getMonth() && now.getDate() < dob.getDate())
  if (beforeBirthday) age -= 1
  return age
}

export function isStale(measuredAtUtc?: string | null, minutes = 5): boolean {
  if (!measuredAtUtc) return true
  const diff = Date.now() - new Date(measuredAtUtc).getTime()
  return Number.isNaN(diff) ? true : diff > minutes * 60_000
}
