export type Category = 'kitchen' | 'laundry' | 'cleaning' | 'kids' | 'entry' | 'other'
export type TaskKind = 'accumulating' | 'slot' | 'onDemand'
export type IntervalUnit = 'day' | 'week' | 'month' | 'year'
export type Energy = 'low' | 'mid' | 'high'

export interface Interval { value: number; unit: IntervalUnit }

export interface TaskInput {
  name: string
  category: Category
  estMinutes: number
  kind: TaskKind
  interval: Interval | null
  /** 0 = Sunday … 6 = Saturday */
  days: number[]
  isMust: boolean
}

export interface Task extends TaskInput {
  id: string
  isPaused: boolean
  lastDone: string | null
  /** Accumulating: next due date; slot: next scheduled day. */
  nextDue: string | null
}

export interface PlanItem { task: Task; isDone: boolean; isQuickWin: boolean; isManual: boolean }

export interface WeekDayLoad { date: string; dayOfWeek: number; minutes: number; isHeavy: boolean; isToday: boolean }

export interface Plan {
  date: string
  dayOfWeek: number
  energy: Energy
  capacityMinutes: number
  isHeavyDay: boolean
  deferredCount: number
  items: PlanItem[]
  /** Tasks taken off today by hand that would otherwise be on the list. */
  removed: Task[]
  weekly: { done: number; goal: number }
  week: WeekDayLoad[]
}

export interface DayProfile { capacityMinutes: number; isHeavy: boolean }

export interface Me {
  user: { id: string; email: string; displayName: string }
  household: {
    id: string
    name: string
    isOnboarded: boolean
    weeklyGoal: number
    timeZoneId: string
    days: DayProfile[]
  }
  reminder: { enabled: boolean; time: string }
}

export interface LibraryItem extends TaskInput { key: string; selectedByDefault: boolean }

export interface Member { id: string; displayName: string; email: string; isMe: boolean }
