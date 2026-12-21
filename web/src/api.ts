import type { DayProfile, Energy, LibraryItem, Me, Member, Plan, Task, TaskInput } from './types'

export class ApiError extends Error {
  constructor(public status: number, message: string) { super(message) }
}

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  const res = await fetch('/api' + path, {
    method,
    credentials: 'same-origin',
    headers: body === undefined ? { 'X-Seder': '1' } : { 'Content-Type': 'application/json', 'X-Seder': '1' },
    body: body === undefined ? undefined : JSON.stringify(body)
  })
  if (!res.ok) {
    let msg = 'משהו השתבש. נסו שוב בעוד רגע.'
    try {
      const p = await res.json()
      // ASP.NET ProblemDetails: title, or the first validation error.
      msg = p.detail || (p.errors && Object.values(p.errors).flat()[0]) || p.title || msg
    } catch { /* not JSON */ }
    throw new ApiError(res.status, msg as string)
  }
  return res.status === 204 ? (undefined as T) : res.json()
}

export const api = {
  me: () => call<Me>('GET', '/me'),
  register: (b: { email: string; password: string; displayName: string; householdName: string; inviteCode?: string }) =>
    call<void>('POST', '/auth/register', b),
  login: (b: { email: string; password: string }) => call<void>('POST', '/auth/login', b),
  logout: () => call<void>('POST', '/auth/logout'),

  library: () => call<LibraryItem[]>('GET', '/library'),
  onboard: (b: { tasks: TaskInput[]; days: DayProfile[] }) => call<void>('POST', '/onboarding', b),

  today: (energy: Energy) => call<Plan>('GET', `/today?energy=${energy}`),
  complete: (id: string, date: string) => call<void>('POST', `/tasks/${id}/completions/${date}`),
  uncomplete: (id: string, date: string) => call<void>('DELETE', `/tasks/${id}/completions/${date}`),

  /** Hand changes to a day's list. restore = back to the automatic plan. */
  changeDay: (date: string, id: string, action: 'add' | 'remove' | 'restore') => call<void>('POST', `/days/${date}/tasks/${id}/${action}`),

  tasks: () => call<Task[]>('GET', '/tasks'),
  createTask: (t: TaskInput) => call<Task>('POST', '/tasks', t),
  updateTask: (id: string, t: TaskInput) => call<Task>('PUT', `/tasks/${id}`, t),
  pauseTask: (id: string, paused: boolean) => call<void>('PUT', `/tasks/${id}/paused`, { paused }),
  deleteTask: (id: string) => call<void>('DELETE', `/tasks/${id}`),

  updateHousehold: (b: { name: string; weeklyGoal: number; days: DayProfile[] }) => call<void>('PUT', '/household', b),
  updateReminder: (b: { enabled: boolean; time: string }) => call<void>('PUT', '/me/reminder', b),
  members: () => call<Member[]>('GET', '/household/members'),
  invite: () => call<{ code: string; expiresAt: string }>('POST', '/household/invites')
}
