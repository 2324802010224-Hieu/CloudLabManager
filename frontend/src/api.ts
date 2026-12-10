import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useSyncExternalStore } from 'react'

export type Role = 'Administrator' | 'Lecturer' | 'Student'
export interface Person {
  id: string; name: string; email: string; role: Role; studentRef: string; identityRef: string; enabled: boolean
}
export interface Session { token: string; expiresAt: string; user: Person; mode: 'Demo' | 'Local' | 'Aws' }
export interface Course { id: string; name: string; semester: string; description: string; lecturerId: string; students: number; assignments: number }
export interface Assignment { id: string; classId: string; templateId: string; profileId: string; name: string; startsAt: string; endsAt: string; retention: string }
export interface Template { id: string; name: string; description: string; instructions: string; criteria: string; enabled: boolean }
export interface Profile { id: string; name: string; cpu: number; memory: number; storage: number; pods: number }
export interface Lab extends Pick<Profile, 'id' | 'cpu' | 'memory' | 'storage' | 'pods'> {
  classId: string; studentId: string; studentRef: string; identityRef: string; namespace: string;
  assignmentId: string; templateId: string; profileId: string; expiresAt: string; createdAt: string;
  provisionedAt?: string; retiredAt?: string; lifecycle: string; status: string; retention: string;
  mode: Session['mode'];
  syncStatus?: string; healthStatus?: string; gitCommitSha?: string; lastError?: string; estimatedCost?: number;
  inventory?: string; namespaceUid?: string
}
export interface Usage {
  id: number; labId: string; at: string; cpuMilli?: number; memoryMiB?: number; pods?: number;
  cpuRequestMilli?: number; memoryRequestMiB?: number; cpuLimitMilli?: number; memoryLimitMiB?: number;
  storageMiB?: number; podStatus?: string; source: string
}
export interface Audit { id: number; at: string; action: string; target: string; classId?: string }
export interface DashboardData {
  classes: number; students: number; ready: number; pending: number; retired: number; expiring: number; failed: number; retiring: number;
  cpu: number; ram: number; cost: number; successRate?: number; hourly: { at: string; cpu: number; ram: number }[];
  recentProvision: { name: string; seconds: number }[]; recent: Lab[]; activity: Audit[]; updatedAt?: string
}
type Listener = () => void
const listeners = new Set<Listener>()
let current: Session | null = null
try {
  const saved = JSON.parse(sessionStorage.getItem('cloudlab-session') || 'null') as Session | null
  if (saved && Date.parse(saved.expiresAt) > Date.now()) current = saved
} catch { sessionStorage.removeItem('cloudlab-session') }
export function setSession(session: Session | null) {
  current = session
  if (session) sessionStorage.setItem('cloudlab-session', JSON.stringify(session))
  else sessionStorage.removeItem('cloudlab-session')
  listeners.forEach(listener => listener())
}
export function useSession() {
  return useSyncExternalStore(listener => {
    listeners.add(listener)
    return () => { listeners.delete(listener) }
  }, () => current)
}

export class ApiError extends Error {
  constructor(public readonly status: number, message: string) { super(message) }
}

async function request(path: string, init?: RequestInit) {
  const headers = new Headers(init?.headers)
  if (current) headers.set('Authorization', 'Bearer ' + current.token)
  if (typeof init?.body === 'string') headers.set('Content-Type', 'application/json')
  const response = await fetch('/api' + path, { ...init, headers })
  if (!response.ok) {
    if (response.status === 401 && path !== '/auth/login') setSession(null)
    const body = await response.json().catch(() => ({}))
    const validation = body.errors ? Object.values(body.errors).flat().join(' ') : null
    throw new ApiError(response.status, body.detail || validation || ({
      403: 'Bạn không có quyền sử dụng chức năng này.',
      404: 'Không tìm thấy dữ liệu yêu cầu.',
      429: 'Đã gửi quá nhiều yêu cầu. Vui lòng thử lại sau.',
      503: 'Nguồn dữ liệu chưa phản hồi.',
    } as Record<number, string>)[response.status] || 'Không thể xử lý yêu cầu. Vui lòng thử lại.')
  }
  return response
}

export async function api<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await request(path, init)
  return response.status === 204 || response.headers.get('content-length') === '0' ? undefined as T : response.json()
}

export function useApi<T>(path: string, interval?: number, enabled = true) {
  const session = useSession()
  return useQuery({ queryKey: [session?.user.id, path], queryFn: () => api<T>(path),
    refetchInterval: interval, enabled, retry: false })
}

export function useAction<T = unknown>(path: string, method = 'POST') {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (body?: unknown) => api<T>(path, { method, body: body instanceof FormData ? body : body === undefined ? undefined : JSON.stringify(body) }),
    onSuccess: () => client.invalidateQueries(),
  })
}

export async function download(path: string, filename: string) {
  const response = await request(path)
  const url = URL.createObjectURL(await response.blob())
  const link = document.createElement('a')
  link.href = url
  link.download = filename
  link.click()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

export const date = (value?: string) => value ? new Intl.DateTimeFormat('vi-VN', {
  dateStyle: 'short', timeStyle: 'short', timeZone: 'Asia/Ho_Chi_Minh',
}).format(new Date(value)) : '—'
export const hour = (value: string) => new Intl.DateTimeFormat('vi-VN', {
  hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Ho_Chi_Minh',
}).format(new Date(value))
export const money = (value?: number) => value == null ? '—' : new Intl.NumberFormat('en-US', {
  style: 'currency', currency: 'USD', maximumFractionDigits: 3,
}).format(value)
export const num = (value?: number) => value == null ? '—' : new Intl.NumberFormat('vi-VN', { maximumFractionDigits: 1 }).format(value)
export const localValue = (value = new Date()) => {
  const shifted = new Date(value.getTime() - value.getTimezoneOffset() * 60_000)
  return shifted.toISOString().slice(0, 16)
}
