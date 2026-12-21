import { useEffect, useRef, type ReactNode } from 'react'
import type { Category, Interval, IntervalUnit, Task, TaskInput } from './types'

export const CATS: Record<Category, { name: string; color: string; icon: string; emoji: string }> = {
  kitchen: { name: 'מטבח', color: '#F07A2B', emoji: '🍽️', icon: 'M4 11h16v5a4 4 0 0 1-4 4H8a4 4 0 0 1-4-4zM2 11h20M9 7c0-1.5 1-2 1-3.5M14 7c0-1.5 1-2 1-3.5' },
  laundry: { name: 'כביסה', color: '#2F7BEA', emoji: '🧺', icon: 'M6 3h12a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM12 9.5a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM7.5 6.5h2' },
  cleaning: { name: 'ניקיון', color: '#159B80', emoji: '🧹', icon: 'M12 3v4M12 17v4M3 12h4M17 12h4M6 6l2.5 2.5M15.5 15.5L18 18M6 18l2.5-2.5M15.5 8.5L18 6' },
  kids: { name: 'חדרי ילדים', color: '#E2468C', emoji: '🧸', icon: 'M8.5 3L3 6l2 4 2-1v12h10V9l2 1 2-4-5.5-3a3.5 3.5 0 0 1-7 0z' },
  entry: { name: 'כניסה', color: '#D99A00', emoji: '🚪', icon: 'M7 3h10a1 1 0 0 1 1 1v17H6V4a1 1 0 0 1 1-1zM3 21h18M14.5 12h.5' },
  other: { name: 'כללי', color: '#7C6BE0', emoji: '✨', icon: 'M12 3l1.8 4.7L18.5 9.5l-4.7 1.8L12 16l-1.8-4.7L5.5 9.5l4.7-1.8z' }
}
export const CAT_KEYS = Object.keys(CATS) as Category[]

export const DAYS = ['א', 'ב', 'ג', 'ד', 'ה', 'ו', 'ש']
export const DAY_NAMES = ['ראשון', 'שני', 'שלישי', 'רביעי', 'חמישי', 'שישי', 'שבת']
export const UNITS: Record<IntervalUnit, [string, string]> = { day: ['יום', 'ימים'], week: ['שבוע', 'שבועות'], month: ['חודש', 'חודשים'], year: ['שנה', 'שנים'] }

/** Frequency choices offered in the onboarding library. */
export const PRESETS: { label: string; interval: Interval }[] = [
  { label: 'כל יום', interval: { value: 1, unit: 'day' } },
  { label: 'כל יומיים', interval: { value: 2, unit: 'day' } },
  { label: 'כל 3 ימים', interval: { value: 3, unit: 'day' } },
  { label: 'כל שבוע', interval: { value: 1, unit: 'week' } },
  { label: 'כל שבועיים', interval: { value: 2, unit: 'week' } },
  { label: 'כל חודש', interval: { value: 1, unit: 'month' } },
  { label: 'כל חודשיים', interval: { value: 2, unit: 'month' } },
  { label: 'כל 3 חודשים', interval: { value: 3, unit: 'month' } },
  { label: 'כל חצי שנה', interval: { value: 6, unit: 'month' } },
  { label: 'כל שנה', interval: { value: 1, unit: 'year' } }
]
const approxDays = (i: Interval) => i.value * { day: 1, week: 7, month: 30, year: 365 }[i.unit]
export const presetKey = (i: Interval) => `${i.value}${i.unit}`

export function freqText(t: Pick<TaskInput, 'kind' | 'interval' | 'days'>): string {
  if (t.kind === 'onDemand') return 'לפי הצורך'
  if (t.kind === 'slot') return t.days.length === 7 ? 'כל יום' : 'בימים ' + t.days.map(d => DAYS[d]).join(', ')
  const i = t.interval!
  const preset = PRESETS.find(p => presetKey(p.interval) === presetKey(i))
  if (preset) return preset.label
  return `כל ${i.value} ${UNITS[i.unit][1]}`
}

export const weeklyMinutes = (t: TaskInput) =>
  t.kind === 'onDemand' ? 0 : t.kind === 'slot' ? t.estMinutes * t.days.length : (t.estMinutes * 7) / approxDays(t.interval!)

export function hours(min: number): string {
  const q = Math.round(min / 15) * 15, h = Math.floor(q / 60), r = q % 60
  if (!h) return `${q} דקות`
  const word = r === 30 ? `${h} וחצי` : r === 15 ? `${h} ורבע` : r === 45 ? `${h + 1} פחות רבע` : `${h}`
  return (word === '1' ? 'שעה' : word === '2' ? 'שעתיים' : word + ' שעות')
}

/** "YYYY-MM-DD" → whole days from today (local). */
export function daysFrom(today: string, date: string): number {
  const p = (s: string) => { const [y, m, d] = s.split('-').map(Number); return Date.UTC(y, m - 1, d) }
  return Math.round((p(date) - p(today)) / 864e5)
}

export function nextText(t: Task, today: string): { text: string; waiting: boolean } {
  if (t.isPaused) return { text: 'מושהית', waiting: false }
  if (t.kind === 'onDemand') return { text: 'כשצריך', waiting: false }
  if (!t.nextDue) return { text: '—', waiting: false }
  const n = daysFrom(today, t.nextDue)
  if (t.kind === 'accumulating' && n <= 0) return { text: 'מחכה לך', waiting: true }
  if (n <= 0) return { text: 'היום', waiting: false }
  if (n === 1) return { text: 'מחר', waiting: false }
  if (t.kind === 'slot' || n < 14) return { text: n < 7 && t.kind === 'slot' ? 'ביום ' + DAY_NAMES[(new Date().getDay() + n) % 7] : `בעוד ${n} ימים`, waiting: false }
  if (n < 60) return { text: `בעוד ${Math.round(n / 7)} שבועות`, waiting: false }
  return { text: `בעוד ${Math.round(n / 30)} חודשים`, waiting: false }
}

export function Icon({ d, size = 20, stroke = 2, color = 'currentColor' }: { d: string; size?: number; stroke?: number; color?: string }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth={stroke}
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d={d} /></svg>
  )
}
export const CHECK = 'M5 12.5l4.5 4.5L19 7.5'

export function CatTile({ cat, size = 40 }: { cat: Category; size?: number }) {
  return <span className="tile" style={{ '--c': CATS[cat].color, width: size, height: size } as React.CSSProperties}>
    <Icon d={CATS[cat].icon} size={Math.round(size / 2)} /></span>
}

export function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const prev = document.activeElement as HTMLElement | null
    ref.current?.querySelector<HTMLElement>('input,button')?.focus()
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose() }
    addEventListener('keydown', onKey)
    return () => { removeEventListener('keydown', onKey); prev?.focus?.() }
  }, [onClose])
  return (
    <div className="dlg" onMouseDown={e => { if (e.target === e.currentTarget) onClose() }}>
      <div className="pan" role="dialog" aria-modal="true" aria-label={title} ref={ref}>{children}</div>
    </div>
  )
}

let toastTimer: number | undefined
export function toast(msg: string) {
  const el = document.getElementById('toast')
  if (!el) return
  el.textContent = msg
  el.hidden = false
  clearTimeout(toastTimer)
  toastTimer = window.setTimeout(() => { el.hidden = true }, 2600)
}

export function Switch({ checked, onChange, label, sub }: { checked: boolean; onChange: (v: boolean) => void; label: string; sub?: string }) {
  return (
    <button type="button" className="sw" role="switch" aria-checked={checked} onClick={() => onChange(!checked)}>
      <span><b>{label}</b>{sub && <><br /><span className="sub sm">{sub}</span></>}</span><i />
    </button>
  )
}
