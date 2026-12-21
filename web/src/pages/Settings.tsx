import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../api'
import type { DayProfile, Me } from '../types'
import { DAY_NAMES, hours, Switch, toast } from '../ui'

export function Settings({ me }: { me: Me }) {
  const qc = useQueryClient()
  const [name, setName] = useState(me.household.name)
  const [goal, setGoal] = useState(me.household.weeklyGoal)
  const [days, setDays] = useState<DayProfile[]>(me.household.days)
  const [rem, setRem] = useState(me.reminder)
  const [busy, setBusy] = useState(false)
  const members = useQuery({ queryKey: ['members'], queryFn: api.members })
  const [invite, setInvite] = useState<string | null>(null)

  const dirty = name !== me.household.name || goal !== me.household.weeklyGoal || JSON.stringify(days) !== JSON.stringify(me.household.days)

  async function saveHousehold() {
    setBusy(true)
    try {
      await api.updateHousehold({ name, weeklyGoal: goal, days })
      await qc.invalidateQueries()
      toast('נשמר')
    } catch (e) { toast((e as Error).message) } finally { setBusy(false) }
  }

  async function saveReminder(next: typeof rem) {
    setRem(next)
    try { await api.updateReminder(next); qc.invalidateQueries({ queryKey: ['me'] }); toast(next.enabled ? `תזכורת יומית ב־${next.time}` : 'התזכורת כובתה') }
    catch (e) { toast((e as Error).message); setRem(me.reminder) }
  }

  async function makeInvite() {
    try {
      const r = await api.invite()
      setInvite(`${location.origin}/?invite=${encodeURIComponent(r.code)}`)
    } catch (e) { toast((e as Error).message) }
  }

  async function copyInvite() {
    try { await navigator.clipboard.writeText(invite!); toast('הקישור הועתק') } catch { toast('אפשר לסמן את הקישור ולהעתיק') }
  }

  async function logout() {
    await api.logout().catch(() => {})
    qc.clear()
    location.hash = ''
    location.reload()
  }

  return (
    <>
      <div className="top"><div className="col"><h1>הגדרות</h1><span className="sub">כמה זמן יש בכל יום, ומי שותף בבית</span></div></div>
      <div className="row2">
        <section className="card col-main">
          <h3>זמן לכל יום (בכוח בינוני)</h3>
          {days.map((d, i) => (
            <div key={i} className="dayrow">
              <b className="dname">{DAY_NAMES[i]}</b>
              <label className="row"><span className="vh">דקות ביום {DAY_NAMES[i]}</span>
                <input className="inp num" type="number" min={0} max={600} step={5} id={'cap-' + i} value={d.capacityMinutes}
                  onChange={e => setDays(days.map((x, j) => (j === i ? { ...x, capacityMinutes: Math.max(0, Math.min(600, +e.target.value || 0)) } : x)))} /> דקות</label>
              <button className="chip push" style={{ '--c': '#C2560F' } as React.CSSProperties} aria-pressed={d.isHeavy}
                onClick={() => setDays(days.map((x, j) => (j === i ? { ...x, isHeavy: !x.isHeavy } : x)))}>יום עמוס</button>
            </div>
          ))}
          <span className="sub">סך הכול {hours(days.reduce((s, d) => s + d.capacityMinutes, 0))} בשבוע</span>
          <label className="fl"><span>שם משק הבית</span><input className="inp" id="hh-name" value={name} maxLength={60} onChange={e => setName(e.target.value)} /></label>
          <label className="fl"><span>יעד שבועי (משימות)</span><input className="inp num" id="goal" type="number" min={1} max={500} value={goal} onChange={e => setGoal(Math.max(1, +e.target.value || 1))} /></label>
          <button className="btn" disabled={!dirty || busy} onClick={saveHousehold}>שמירת השינויים</button>
        </section>
        <aside className="col-side">
          <section className="card col">
            <h3>תזכורת יומית במייל</h3>
            <Switch checked={rem.enabled} onChange={v => saveReminder({ ...rem, enabled: v })} label="לשלוח לי כל ערב" sub={`ל־${me.user.email}, עם המשימות של מחר`} />
            <label className="fl"><span>שעה</span>
              <input className="inp" type="time" id="rem-time" value={rem.time} disabled={!rem.enabled}
                onChange={e => setRem({ ...rem, time: e.target.value })} onBlur={() => rem.time !== me.reminder.time && saveReminder(rem)} /></label>
          </section>
          <section className="card col">
            <h3>בני הבית</h3>
            {members.data?.map(m => <div key={m.id} className="spread"><b>{m.displayName}{m.isMe && ' (אני)'}</b><span className="sub sm" dir="ltr">{m.email}</span></div>)}
            {invite
              ? <><input className="inp" readOnly dir="ltr" value={invite} aria-label="קישור הזמנה" onFocus={e => e.currentTarget.select()} />
                  <button className="btn2" onClick={copyInvite}>העתקת הקישור</button>
                  <span className="sub sm">הקישור תקף לשבוע. מי שנרשם דרכו מצטרף לרשימה המשותפת.</span></>
              : <button className="btn2" onClick={makeInvite}>הזמנת בן או בת בית</button>}
          </section>
          <section className="card col">
            <h3>חשבון</h3>
            <span className="sub">מחובר/ת בתור {me.user.displayName}</span>
            <button className="btn2" onClick={logout}>יציאה</button>
          </section>
        </aside>
      </div>
    </>
  )
}
