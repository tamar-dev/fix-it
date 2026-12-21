import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../api'
import type { Me, Task, TaskInput } from '../types'
import { CAT_KEYS, CATS, CatTile, DAYS, Dialog, freqText, hours, nextText, Switch, toast, UNITS, weeklyMinutes } from '../ui'

const approx = (t: Task) => t.kind !== 'accumulating' ? 0 : t.interval!.value * { day: 1, week: 7, month: 30, year: 365 }[t.interval!.unit]
const GROUPS: { title: string; test: (t: Task) => boolean }[] = [
  { title: 'לפי הצורך', test: t => t.kind === 'onDemand' },
  { title: 'כל יום / בימים קבועים', test: t => t.kind === 'slot' || approx(t) === 1 },
  { title: 'כל כמה ימים', test: t => approx(t) > 1 && approx(t) < 7 },
  { title: 'כל שבוע–שבועיים', test: t => approx(t) >= 7 && approx(t) < 30 },
  { title: 'כל חודש', test: t => approx(t) >= 30 && approx(t) < 90 },
  { title: 'רבעון ומעלה', test: t => approx(t) >= 90 }
]
const today = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}` }

export function Tasks({ me: _me }: { me: Me }) {
  const q = useQuery({ queryKey: ['tasks'], queryFn: api.tasks })
  const [byRoom, setByRoom] = useState(false)
  const [editing, setEditing] = useState<Task | 'new' | null>(null)

  if (q.isPending) return <div className="empty">טוען…</div>
  if (q.isError) return <div className="card empty">{(q.error as Error).message}</div>
  const tasks = q.data
  const mins = tasks.filter(t => !t.isPaused).reduce((s, t) => s + weeklyMinutes(t), 0)
  const t0 = today()
  const groups = byRoom
    ? CAT_KEYS.map(c => ({ title: CATS[c].name, items: tasks.filter(t => t.category === c) }))
    : GROUPS.map(g => ({ title: g.title, items: tasks.filter(g.test) }))

  return (
    <>
      <div className="top">
        <div className="col"><h1>המשימות שלי</h1><span className="sub">{tasks.length} משימות · כ־{hours(mins)} בשבוע</span></div>
        <div className="row wrap">
          <div className="chips" role="group" aria-label="תצוגה">
            <button className="chip" aria-pressed={!byRoom} onClick={() => setByRoom(false)}>לפי תדירות</button>
            <button className="chip" aria-pressed={byRoom} onClick={() => setByRoom(true)}>לפי חדר</button>
          </div>
          <button className="btn" onClick={() => setEditing('new')}>+ משימה חדשה</button>
        </div>
      </div>
      <div className="grid-groups">
        {groups.filter(g => g.items.length).map(g => (
          <section key={g.title} className="col">
            <h3 className="spread">{g.title}<span className="sub sm">{g.items.length}</span></h3>
            {g.items.map(t => {
              const nx = nextText(t, t0)
              return (
                <button key={t.id} className={'task' + (t.isPaused ? ' paused' : '')} style={{ '--c': CATS[t.category].color } as React.CSSProperties} onClick={() => setEditing(t)}>
                  <CatTile cat={t.category} />
                  <span className="tx"><b>{t.name}</b>
                    <span className="meta">{freqText(t)} · {t.estMinutes} דק׳{t.kind === 'slot' && <span className="tag t-slot">ימים קבועים</span>}</span></span>
                  <span className={'tag nowrap ' + (nx.waiting ? 't-must' : 't-later')}>{nx.text}</span>
                </button>
              )
            })}
          </section>
        ))}
      </div>
      {!tasks.length && <div className="card empty">אין משימות עדיין. אפשר להוסיף משימה חדשה, או לבחור מהספרייה בהגדרות.</div>}
      {editing && <TaskEditor task={editing === 'new' ? null : editing} onClose={() => setEditing(null)} />}
    </>
  )
}

const blank: TaskInput = { name: '', category: 'cleaning', estMinutes: 15, kind: 'accumulating', interval: { value: 1, unit: 'week' }, days: [], isMust: false }

function TaskEditor({ task, onClose }: { task: Task | null; onClose: () => void }) {
  const qc = useQueryClient()
  const [t, setT] = useState<TaskInput>(task ? { ...task, interval: task.interval ?? { value: 1, unit: 'week' } } : blank)
  const [paused, setPaused] = useState(task?.isPaused ?? false)
  const [confirmDel, setConfirmDel] = useState(false)
  const [busy, setBusy] = useState(false)
  const set = (p: Partial<TaskInput>) => setT({ ...t, ...p })
  const iv = t.interval!

  const preview = t.kind === 'accumulating'
    ? `נספר מהביצוע האחרון · ${freqText(t)}`
    : t.kind === 'onDemand' ? 'לא נכנסת לבד. מוסיפים אותה להיום כשצריך, בכפתור "הוספת משימה להיום".'
    : t.days.length ? `${freqText(t)} · אם עבר היום – מדלגים, בלי צבירה` : 'יש לבחור לפחות יום אחד'

  async function save() {
    if (!t.name.trim()) { toast('צריך לתת שם למשימה'); return }
    if (t.kind === 'slot' && !t.days.length) { toast('יש לבחור לפחות יום אחד'); return }
    setBusy(true)
    try {
      const body = { ...t, name: t.name.trim(), interval: t.kind === 'accumulating' ? iv : null, days: t.kind === 'slot' ? t.days : [] }
      if (task) {
        await api.updateTask(task.id, body)
        if (paused !== task.isPaused) await api.pauseTask(task.id, paused)
      } else {
        const created = await api.createTask(body)
        if (paused) await api.pauseTask(created.id, true)
      }
      await qc.invalidateQueries({ queryKey: ['tasks'] }); qc.invalidateQueries({ queryKey: ['today'] })
      toast(task ? 'נשמר' : 'המשימה נוספה'); onClose()
    } catch (e) { toast((e as Error).message) } finally { setBusy(false) }
  }

  async function remove() {
    if (!confirmDel) { setConfirmDel(true); return }
    setBusy(true)
    try {
      await api.deleteTask(task!.id)
      await qc.invalidateQueries({ queryKey: ['tasks'] }); qc.invalidateQueries({ queryKey: ['today'] })
      toast('המשימה נמחקה'); onClose()
    } catch (e) { toast((e as Error).message) } finally { setBusy(false) }
  }

  return (
    <Dialog title={task ? 'עריכת משימה' : 'משימה חדשה'} onClose={onClose}>
      <div className="spread"><h2>{task ? 'עריכת משימה' : 'משימה חדשה'}</h2><button className="btn2" onClick={onClose}>ביטול</button></div>
      <label className="fl"><span>שם המשימה</span>
        <input className="inp" id="task-name" value={t.name} maxLength={80} placeholder="למשל: ניקוי מקרר" onChange={e => set({ name: e.target.value })} /></label>
      <div className="fl"><span>חדר</span><div className="chips">
        {CAT_KEYS.map(c => <button key={c} className="chip" style={{ '--c': CATS[c].color } as React.CSSProperties} aria-pressed={t.category === c} onClick={() => set({ category: c })}>{CATS[c].name}</button>)}
      </div></div>
      <div className="fl"><span>זמן משוער (דקות)</span><div className="chips">
        {[5, 10, 15, 20, 30, 45, 60, 90].map(m => <button key={m} className="chip mins" aria-pressed={t.estMinutes === m} onClick={() => set({ estMinutes: m })}>{m}</button>)}
      </div></div>
      <div className="fl"><span>מתי היא נכנסת לרשימה?</span><div className="three">
        <button className="en" style={{ '--c': '#5B4BDB' } as React.CSSProperties} aria-pressed={t.kind === 'accumulating'} onClick={() => set({ kind: 'accumulating' })}>
          <b>כל כמה זמן</b><span>לא הספקתי? מחכה לי</span></button>
        <button className="en" style={{ '--c': '#5B4BDB' } as React.CSSProperties} aria-pressed={t.kind === 'slot'}
          onClick={() => set({ kind: 'slot', days: t.days.length ? t.days : [new Date().getDay()] })}>
          <b>בימים קבועים</b><span>עבר היום? מדלגים</span></button>
        <button className="en" style={{ '--c': '#5B4BDB' } as React.CSSProperties} aria-pressed={t.kind === 'onDemand'} onClick={() => set({ kind: 'onDemand' })}>
          <b>לפי הצורך</b><span>רק כשמוסיפים אותה</span></button>
      </div></div>
      <div className="card fl"><span>תדירות</span>
        {t.kind === 'accumulating' ? (
          <div className="row wrap"><b>כל</b>
            <div className="stepper">
              <button className="chip" aria-label="הוספה" onClick={() => set({ interval: { ...iv, value: Math.min(30, iv.value + 1) } })}>+</button>
              <b>{iv.value}</b>
              <button className="chip" aria-label="הפחתה" onClick={() => set({ interval: { ...iv, value: Math.max(1, iv.value - 1) } })}>−</button>
            </div>
            <div className="chips">{(Object.keys(UNITS) as (keyof typeof UNITS)[]).map(u =>
              <button key={u} className="chip" aria-pressed={iv.unit === u} onClick={() => set({ interval: { ...iv, unit: u } })}>{UNITS[u][iv.value === 1 ? 0 : 1]}</button>)}</div>
          </div>
        ) : t.kind === 'slot' && (
          <div className="g7">{DAYS.map((d, i) => (
            <button key={i} className="chip" aria-pressed={t.days.includes(i)}
              onClick={() => set({ days: t.days.includes(i) ? t.days.filter(x => x !== i) : [...t.days, i].sort() })}>{d}</button>))}</div>
        )}
        <b className="ok-text">{preview}</b>
      </div>
      <Switch checked={t.isMust} onChange={v => set({ isMust: v })} label="חובה ביום שלה" sub="לא יורדת גם כשיש מעט כוח או ביום עמוס" />
      <Switch checked={paused} onChange={setPaused} label="השהיה" sub="למשל לעונה מסוימת – לא תופיע עד שמבטלים את ההשהיה" />
      <div className="row wrap">
        <button className="btn grow" disabled={busy} onClick={save}>שמירה</button>
        {task && <button className="btn2 danger" disabled={busy} onClick={remove}>{confirmDel ? 'בטוח? למחוק' : 'מחיקה'}</button>}
      </div>
    </Dialog>
  )
}
