import { useState } from 'react'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../api'
import type { Energy, Me, Plan, PlanItem, Task } from '../types'
import { CATS, CatTile, CHECK, DAY_NAMES, DAYS, daysFrom, Dialog, freqText, Icon, toast } from '../ui'

const X = 'M6 6l12 12M18 6L6 18'

const ENERGY: { id: Energy; name: string; sub: string; factor: number; color: string }[] = [
  { id: 'low', name: 'מעט כוח', sub: 'רק החובה ומשהו קטן', factor: 0.45, color: '#2F7BEA' },
  { id: 'mid', name: 'כוח בינוני', sub: 'תוכנית רגילה', factor: 1, color: '#F07A2B' },
  { id: 'high', name: 'הרבה מרץ', sub: 'מתקדמים גם בגדולות', factor: 1.6, color: '#E2468C' }
]
const ENERGY_KEY = 'seder-energy'
const readEnergy = (): Energy => {
  try {
    const [day, e] = (localStorage.getItem(ENERGY_KEY) ?? '').split('|')
    if (day === new Date().toDateString() && ENERGY.some(x => x.id === e)) return e as Energy
  } catch { /* storage unavailable */ }
  return 'mid'
}

const RLM = '\u200F'
export function shareText(plan: Plan): string {
  const items = [...plan.items].sort((a, b) => +b.isDone - +a.isDone)
  const done = items.filter(i => i.isDone)
  const min = done.reduce((s, i) => s + i.task.estMinutes, 0)
  return [
    RLM + '✨ ההספקים שלי היום ✨',
    ...items.map(i => RLM + (i.isDone ? '✅ ' : '⏭️ ') + CATS[i.task.category].emoji + ' ' + i.task.name + (i.isDone ? '' : ' – לפעם הבאה')),
    '',
    `${RLM}💪 ${done.length}/${items.length} · ${min} דקות של עשייה!`
  ].join('\n')
}

export function Today({ me }: { me: Me }) {
  const qc = useQueryClient()
  const [energy, setEnergyState] = useState<Energy>(readEnergy)
  const [ten, setTen] = useState(false)
  const [showDone, setShowDone] = useState(false)
  const [adding, setAdding] = useState(false)
  const q = useQuery({ queryKey: ['today', energy], queryFn: () => api.today(energy) })

  const setEnergy = (e: Energy) => {
    setEnergyState(e)
    try { localStorage.setItem(ENERGY_KEY, new Date().toDateString() + '|' + e) } catch { /* ignore */ }
  }

  const toggle = useMutation({
    mutationFn: (i: PlanItem) => (i.isDone ? api.uncomplete(i.task.id, q.data!.date) : api.complete(i.task.id, q.data!.date)),
    // Optimistic: the tick shows at once, the server confirms after.
    onMutate: async (i: PlanItem) => {
      await qc.cancelQueries({ queryKey: ['today', energy] })
      const prev = qc.getQueryData<Plan>(['today', energy])
      if (prev) qc.setQueryData<Plan>(['today', energy], {
        ...prev,
        items: prev.items.map(x => (x.task.id === i.task.id ? { ...x, isDone: !x.isDone } : x)),
        weekly: { ...prev.weekly, done: prev.weekly.done + (i.isDone ? -1 : 1) }
      })
      return { prev }
    },
    onError: (e, _i, ctx) => { if (ctx?.prev) qc.setQueryData(['today', energy], ctx.prev); toast((e as Error).message) },
    onSuccess: (_r, i) => {
      const p = qc.getQueryData<Plan>(['today', energy])
      if (!i.isDone && p && p.items.every(x => x.isDone)) setTimeout(() => setShowDone(true), 350)
    },
    onSettled: () => { qc.invalidateQueries({ queryKey: ['today'] }); qc.invalidateQueries({ queryKey: ['tasks'] }) }
  })

  const change = useMutation({
    mutationFn: (v: { id: string; action: 'add' | 'remove' | 'restore' }) => api.changeDay(q.data!.date, v.id, v.action),
    onSuccess: (_r, v) => toast(v.action === 'add' ? 'נוסף להיום' : v.action === 'remove' ? 'הוסר מהיום' : 'הוחזר לרשימה'),
    onError: e => toast((e as Error).message),
    onSettled: () => { qc.invalidateQueries({ queryKey: ['today'] }); qc.invalidateQueries({ queryKey: ['tasks'] }) }
  })

  if (q.isPending) return <div className="empty">טוען…</div>
  if (q.isError) return <div className="card empty">{(q.error as Error).message}</div>
  const plan = q.data

  let list = plan.items
  if (ten) {
    let s = 0
    list = plan.items.filter(i => !i.isDone && s + i.task.estMinutes <= 10 && (s += i.task.estMinutes, true))
  }
  const n = plan.items.length, dn = plan.items.filter(i => i.isDone).length, pr = n ? dn / n : 0
  const left = plan.items.filter(i => !i.isDone).reduce((s, i) => s + i.task.estMinutes, 0)
  const cheer = pr === 1 ? 'סיימת הכול! הבית מודה לך.' : pr >= 0.75 ? 'עוד קצת וזהו – בדרך לערב רגוע.'
    : pr >= 0.5 ? 'כבר באמצע הדרך. ממשיכים בנחת.' : pr > 0 ? 'יופי של התחלה, הגלגל מתגלגל.' : 'מתחילים בקטן – הראשונה הכי קלה.'
  const C = 301.6
  const baseCap = me.household.days[plan.dayOfWeek].capacityMinutes
  const maxLoad = Math.max(...plan.week.map(d => d.minutes), 1)

  return (
    <>
      <div className="top">
        <div className="col">
          <span className="sub">יום {DAY_NAMES[plan.dayOfWeek]}{plan.isHeavyDay && <span className="badge">יום עמוס</span>}</span>
          <h1>{ten ? '10 דקות של סדר' : 'המשימות של היום'}</h1>
        </div>
        <button className="btn2 btn-warm" onClick={() => setTen(!ten)}>{ten ? 'חזרה לרשימה המלאה' : 'יש לי רק 10 דקות'}</button>
      </div>
      <div className="row2">
        <div className="col-main">
          <div className="energy" role="group" aria-label="כמה כוח יש לך היום">
            {ENERGY.map(e => (
              <button key={e.id} className="en" style={{ '--c': e.color } as React.CSSProperties} aria-pressed={energy === e.id} onClick={() => setEnergy(e.id)}>
                <b>{e.name}</b><span>{e.sub} · {Math.round(baseCap * e.factor)}′</span>
              </button>
            ))}
          </div>
          {list.length ? list.map(i => {
            const c = CATS[i.task.category]
            return (
              <div key={i.task.id} className="task-row">
              <button className={'task' + (i.isDone ? ' done' : '')} style={{ '--c': c.color } as React.CSSProperties}
                aria-pressed={i.isDone} onClick={() => toggle.mutate(i)}>
                <span className="box"><Icon d={CHECK} size={18} stroke={3} color="#fff" /></span>
                <CatTile cat={i.task.category} />
                <span className="tx"><b>{i.task.name}</b>
                  <span className="meta">{c.name} · {freqText(i.task)}
                    {i.task.isMust && <span className="tag t-must">חובה</span>}
                    {i.isQuickWin && <span className="tag t-quick">ניצחון קטן</span>}
                    {i.isManual && <span className="tag t-manual">נוסף ידנית</span>}</span></span>
                <span className="min">{i.task.estMinutes} דק׳</span>
              </button>
              {!i.isDone && <button className="rm" aria-label={'הסרה מהיום: ' + i.task.name} title="לא היום"
                disabled={change.isPending} onClick={() => change.mutate({ id: i.task.id, action: 'remove' })}><Icon d={X} size={18} /></button>}
              </div>
            )
          }) : <div className="card empty">{ten ? 'אין משימות פתוחות שנכנסות ב־10 דקות. מגיע לך לנוח.' : 'אין משימות להיום. ערב חופשי!'}</div>}
          {plan.isHeavyDay && plan.deferredCount > 0 && energy !== 'high' &&
            <p className="sub">יום עמוס: {plan.deferredCount} משימות גמישות נדחו ליום רגוע יותר.</p>}
          {!plan.isHeavyDay && plan.deferredCount > 0 &&
            <p className="sub">{plan.deferredCount} משימות שהגיע זמנן לא נכנסו בזמן של היום, והן יחכו למחר.</p>}
          {plan.removed.length > 0 && (
            <div className="removed"><span className="sub sm">הוסרו מהיום:</span>
              {plan.removed.map(t => <button key={t.id} className="chip" onClick={() => change.mutate({ id: t.id, action: 'restore' })}>
                {t.name} · החזרה</button>)}
            </div>
          )}
          <button className="btn2 add" onClick={() => setAdding(true)}>+ הוספת משימה להיום</button>
          <button className="btn" onClick={() => setShowDone(true)}>סיימתי להיום</button>
        </div>
        <aside className="col-side">
          <div className="card ringwrap">
            <div className="ring">
              <svg width="110" height="110" viewBox="0 0 110 110" role="img" aria-label={`${dn} מתוך ${n} משימות בוצעו`}>
                <circle cx="55" cy="55" r="48" fill="none" stroke="color-mix(in srgb,#F07A2B 18%,transparent)" strokeWidth="12" />
                <circle cx="55" cy="55" r="48" fill="none" stroke="#F07A2B" strokeWidth="12" strokeLinecap="round"
                  strokeDasharray={C} strokeDashoffset={(C * (1 - pr)).toFixed(1)} transform="rotate(-90 55 55)" className="ringbar" />
              </svg><b>{dn}/{n}</b></div>
            <div className="col"><b>{cheer}</b><span className="sub">נשארו כ־{left} דק׳ · תקציב היום {plan.capacityMinutes}′</span></div>
          </div>
          <div className="card col">
            <div className="spread"><b>היעד השבועי</b><span className="sub">{Math.min(plan.weekly.done, plan.weekly.goal)} מתוך {plan.weekly.goal}</span></div>
            <div className="bar"><i style={{ width: Math.min(100, (plan.weekly.done / plan.weekly.goal) * 100) + '%' }} /></div>
          </div>
          <div className="card col">
            <b>העומס השבוע (דקות)</b>
            <div className="wk">{plan.week.map(d => (
              <div key={d.date} className={(d.isHeavy ? 'hv ' : '') + (d.isToday ? 'td' : '')}>
                <i style={{ height: Math.max(4, (d.minutes / maxLoad) * 100) + '%' }} title={`${d.minutes} דקות`} />{DAYS[d.dayOfWeek]}</div>
            ))}</div>
            <span className="sub sm">בכתום: ימים עמוסים. בהם נכנסות רק משימות חובה ומשימות בימים קבועים.</span>
          </div>
        </aside>
      </div>
      {adding && <AddDialog plan={plan} onAdd={id => change.mutate({ id, action: 'add' })} onClose={() => setAdding(false)} />}
      {showDone && <DoneDialog plan={qc.getQueryData<Plan>(['today', energy]) ?? plan} onClose={() => setShowDone(false)} />}
    </>
  )
}

function DoneDialog({ plan, onClose }: { plan: Plan; onClose: () => void }) {
  const items = [...plan.items].sort((a, b) => +b.isDone - +a.isDone)
  const done = items.filter(i => i.isDone)
  const min = done.reduce((s, i) => s + i.task.estMinutes, 0)
  const [manual, setManual] = useState(false)

  async function copy() {
    const text = shareText(plan)
    try {
      if (navigator.share && matchMedia('(pointer: coarse)').matches) await navigator.share({ text })
      else { await navigator.clipboard.writeText(text); toast('הטקסט הועתק – אפשר להדביק בוואטסאפ') }
    } catch (e) {
      if ((e as Error).name !== 'AbortError') setManual(true)
    }
  }

  return (
    <Dialog title="כל הכבוד" onClose={onClose}>
      <div className="row">
        <span className="ok big"><Icon d={CHECK} size={28} stroke={2.8} color="#fff" /></span>
        <div><h2>כל הכבוד!</h2><span className="sub">הבית מסודר יותר משהיה בבוקר.</span></div>
      </div>
      <div className="share">
        <b className="share-t">ההספקים שלי היום</b>
        {items.map(i => (
          <div key={i.task.id} className="sr">
            <CatTile cat={i.task.category} size={32} />
            <span className={'grow b' + (i.isDone ? '' : ' muted')}>{i.task.name}</span>
            {i.isDone ? <span className="ok"><Icon d={CHECK} size={15} stroke={3.2} color="#fff" /></span> : <span className="tag t-later">לפעם הבאה</span>}
          </div>
        ))}
        <div className="stats">
          <div style={{ background: '#C2560F' }}><b>{done.length}/{items.length}</b>משימות</div>
          <div style={{ background: '#2F6FD6' }}><b>{min}′</b>עבודה</div>
          <div style={{ background: '#C93478' }}><b>{Math.min(plan.weekly.done, plan.weekly.goal)}/{plan.weekly.goal}</b>יעד שבועי</div>
        </div>
      </div>
      {manual && <textarea className="inp ta" readOnly value={shareText(plan)} aria-label="טקסט לשיתוף" onFocus={e => e.currentTarget.select()} />}
      <div className="row wrap">
        <button className="btn grow" onClick={copy}>שיתוף ההספקים</button>
        <button className="btn2" onClick={onClose}>סגירה</button>
      </div>
    </Dialog>
  )
}

function AddDialog({ plan, onAdd, onClose }: { plan: Plan; onAdd: (id: string) => void; onClose: () => void }) {
  const tasks = useQuery({ queryKey: ['tasks'], queryFn: api.tasks })
  const [find, setFind] = useState('')
  const onList = new Set(plan.items.map(i => i.task.id))
  const f = find.trim()
  const free = (tasks.data ?? []).filter(t => !onList.has(t.id) && !t.isPaused && (!f || t.name.includes(f)))
  const due = (t: Task) => t.kind === 'accumulating' && t.nextDue !== null && daysFrom(plan.date, t.nextDue) <= 0
  const groups: { title: string; items: Task[] }[] = [
    { title: 'לפי הצורך', items: free.filter(t => t.kind === 'onDemand') },
    { title: 'הגיע זמנן', items: free.filter(due) },
    { title: 'אפשר להקדים', items: free.filter(t => t.kind === 'accumulating' && !due(t)).sort((a, b) => (a.nextDue ?? '').localeCompare(b.nextDue ?? '')) },
    { title: 'בימים אחרים', items: free.filter(t => t.kind === 'slot') }
  ]

  return (
    <Dialog title="הוספה להיום" onClose={onClose}>
      <div className="spread"><h2>מה להוסיף להיום?</h2><button className="btn2" onClick={onClose}>סגירה</button></div>
      <input className="inp" id="add-find" type="search" placeholder="חיפוש משימה" value={find} onChange={e => setFind(e.target.value)} />
      {tasks.isPending && <div className="empty">טוען…</div>}
      {groups.filter(g => g.items.length).map(g => (
        <section key={g.title} className="col">
          <h3 className="sm-h">{g.title}</h3>
          {g.items.map(t => (
            <button key={t.id} className="task compact" style={{ '--c': CATS[t.category].color } as React.CSSProperties} onClick={() => onAdd(t.id)}>
              <CatTile cat={t.category} size={34} />
              <span className="tx"><b>{t.name}</b><span className="meta">{freqText(t)} · {t.estMinutes} דק׳</span></span>
              <span className="plus" aria-hidden="true">+</span>
            </button>
          ))}
        </section>
      ))}
      {tasks.data && !free.length && <div className="empty">{f ? 'לא נמצאה משימה כזו.' : 'כל המשימות כבר ברשימה של היום.'}</div>}
      <span className="sub sm">משימה חדשה שעושים רק כשצריך? מוסיפים אותה במסך המשימות, עם תדירות "לפי הצורך".</span>
    </Dialog>
  )
}
