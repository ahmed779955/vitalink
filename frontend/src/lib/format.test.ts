import { describe, expect, it, vi } from 'vitest'
import { ageFromDateOfBirth, formatDateTime, formatNumber, isStale, relativeParts } from './format'

describe('formatNumber', () => {
  it('renders Western digits for clinical values', () => {
    expect(formatNumber(97)).toBe('97')
    expect(formatNumber(36.75, 1)).toBe('36.8')
  })

  it('renders a dash for missing values', () => {
    expect(formatNumber(null)).toBe('—')
    expect(formatNumber(undefined)).toBe('—')
  })
})

describe('formatDateTime', () => {
  it('formats in Cairo time with Western digits', () => {
    const text = formatDateTime('2026-12-05T09:15:00Z')
    expect(text).toMatch(/[0-9]/)
    expect(text).not.toMatch(/[٠-٩]/)
  })

  it('renders a dash for an empty value', () => {
    expect(formatDateTime(null)).toBe('—')
  })
})

describe('relativeParts', () => {
  it('reports minutes, hours and days', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-05T10:00:00Z'))
    expect(relativeParts('2026-12-05T09:57:00Z')).toEqual({ unit: 'minutes', count: 3 })
    expect(relativeParts('2026-12-05T07:00:00Z')).toEqual({ unit: 'hours', count: 3 })
    expect(relativeParts('2026-12-03T10:00:00Z')).toEqual({ unit: 'days', count: 2 })
    expect(relativeParts('2026-12-05T09:59:45Z')).toEqual({ unit: 'now', count: 0 })
    vi.useRealTimers()
  })

  it('returns null when there is no timestamp', () => {
    expect(relativeParts(null)).toBeNull()
  })
})

describe('ageFromDateOfBirth', () => {
  it('subtracts a year before the birthday', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-05T10:00:00Z'))
    expect(ageFromDateOfBirth('2000-12-06')).toBe(25)
    expect(ageFromDateOfBirth('2000-12-05')).toBe(26)
    vi.useRealTimers()
  })
})

describe('isStale', () => {
  it('treats readings older than five minutes as stale', () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-05T10:00:00Z'))
    expect(isStale('2026-12-05T09:50:00Z')).toBe(true)
    expect(isStale('2026-12-05T09:58:00Z')).toBe(false)
    expect(isStale(null)).toBe(true)
    vi.useRealTimers()
  })
})
