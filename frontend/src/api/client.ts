import axios, { AxiosError } from 'axios'
import type { ProblemDetails } from './types'

// The access token lives in memory + sessionStorage (documented trade-off vs httpOnly cookies:
// the API is a separate origin in dev and the prototype has no refresh-token endpoint).
const TOKEN_KEY = 'vitalink.token'
let inMemoryToken: string | null = sessionStorage.getItem(TOKEN_KEY)

export function getToken(): string | null {
  return inMemoryToken
}

export function setToken(token: string | null): void {
  inMemoryToken = token
  if (token) sessionStorage.setItem(TOKEN_KEY, token)
  else sessionStorage.removeItem(TOKEN_KEY)
}

export const api = axios.create({
  baseURL: import.meta.env.VITE_API_BASE_URL ?? '',
  headers: { 'Content-Type': 'application/json' },
})

api.interceptors.request.use((config) => {
  const token = getToken()
  if (token) config.headers.Authorization = `Bearer ${token}`
  return config
})

let onUnauthorized: (() => void) | null = null

/** Registered by the auth provider so a 401 can clear the session and send the user to /login. */
export function setUnauthorizedHandler(handler: () => void): void {
  onUnauthorized = handler
}

api.interceptors.response.use(
  (response) => response,
  (error: AxiosError<ProblemDetails>) => {
    if (error.response?.status === 401) {
      setToken(null)
      onUnauthorized?.()
    }
    return Promise.reject(error)
  },
)

/** Extracts the backend errorCode so the UI can show an Arabic message (errors.<CODE>). */
export function errorCodeOf(error: unknown): string {
  const axiosError = error as AxiosError<ProblemDetails>
  const code = axiosError.response?.data?.errorCode
  if (code) return code
  if (axiosError.response?.status === 401) return 'INVALID_CREDENTIALS'
  if (axiosError.response?.status === 403) return 'ACCESS_DENIED'
  if (axiosError.response?.status === 404) return 'NOT_FOUND'
  return 'NETWORK'
}
