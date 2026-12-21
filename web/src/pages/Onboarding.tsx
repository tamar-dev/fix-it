import { useEffect, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api } from '../api'
import type { Category, DayProfile, LibraryItem, Me } from '../types'
import { CAT_KEYS, CATS, CatTile, CHECK, DAY_NAMES, DAYS, freqText, hours, Icon, PRESETS, presetKey, toast, weeklyMinutes } from '../ui'

type Row = LibraryItem & { on: boolean }
const ON_DEMAND = 'ondemand'

export function Onboarding({ me }: { me: Me }) {
  const qc = useQueryClient()
  const lib = useQuery({ queryKey: ['library'], queryFn: api.library })
  const [rows, setRows] = useState<Row[] | null>(null)
  const [step, setStep] = useState(1)
  const [days, setDays] = useState<DayProfile[]>(me.household.days)
  const [custom, setCustom] = useState({ name: '', category: 'other' as Category, preset: '1week' })
  const [busy, setBusy] = useState(false)

  useEffect(() => { if (lib.data && !rows) setRows(lib.data.map(i => ({ ...i, on: i.selectedByDefault }))) }, [lib.data, rows])
  if (!rows) return <div className="empty">טוען את ספריית המשימות…</div>

  const chosen = rows.filter(r => r.on)
  const need = chosen.reduce((s, r) => s + weeklyMinutes(r), 0)
  const update = (key: string, patch: Partial<Row>) => setRows(rows.map(r => (r.key === key ? { ...r, ...patch } : r)))

  function addCustom() {
    const name = custom.name.trim()
    if (!name) { toast('צריך לכתוב שם למשימה'); return }
    const onDemand = custom.preset === ON_DEMAND
    const interval = onDemand ? { value: 1, unit: 'week' as const } : PRESETS.find(p => presetKey(p.interval) === custom.preset)!.interval
    setRows([...rows!, { key: 'c' + Date.now(), name, category: custom.category, estMinutes: 15, kind: onDemand ? 'onDemand' : 'accumulating', interval, days: [], isMust: false, selectedByDefault: true, on: true }])
    setCustom({ ...custom, name: '' })
    toast('נוסף לרשימה')
  }

  async function finish() {
    setBusy(true)
    try {
      await api.onboard({ tasks: chosen.map(({ name, category, estMinutes, kind, interval, days, isMust }) =>
        ({ name, category, estMinutes, kind, interval: kind === 'accumulating' ? interval : null, days: kind === 'slot' ? days : [], isMust })), days })
      await qc.invalidateQueries()
      toast('הכול מוכן! המשימות פוזרו על פני הזמן, כדי שלא הכול ייפול היום')
    } catch (e) { toast((e as Error).message) } finally { setBusy(false) }
  }

  if (step === 1) return (
    <>
      <div className="steps" aria-hidden="true"><i className="on" /><i /></div>
      <div className="top"><div className="col">
        <span className="sub">שלב 1 מתוך 2 · שלום {me.user.displayName}</span>
        <h1>מה צריך לקרות בבית – ובאיזו תדירות?</h1>
        <span className="sub narrow">מסמנים מה רלוונטי ומכוונים את התדירות. מכאן המערכת זוכרת בשבילך מתי הגיע הזמן של כל דבר. הכול ניתן לשינוי גם אחר כך.</span>
      </div></div>
      <div className="lib">
        {CAT_KEYS.map(c => {
          const its = rows.filter(r => r.category === c)
          if (!its.length) return null
          return (
            <section key={c} className="libg" style={{ '--c': CATS[c].color } as React.CSSProperties}>
              <h3><CatTile cat={c} />{CATS[c].name}<span className="sub sm push">{its.filter(r => r.on).length} מתוך {its.length}</span></h3>
              {its.map(r => (
                <div key={r.key} className={'li' + (r.on ? '' : ' off')}>
                  <button className="ck" role="checkbox" aria-checked={r.on} aria-labelledby={'lb-' + r.key} onClick={() => update(r.key, { on: !r.on })}>
                    <Icon d={CHECK} size={17} stroke={3} color="#fff" /></button>
                  <span className="lbl" id={'lb-' + r.key} onClick={() => update(r.key, { on: !r.on })}>
                    {r.name}<br /><span className="sub sm">{r.estMinutes} דק׳{r.isMust ? ' · חובה' : ''}</span></span>
                  {r.kind === 'slot'
                    ? <span className="fixed">{freqText(r)}</span>
                    : <select className="sel" aria-label={'תדירות: ' + r.name} value={r.kind === 'onDemand' ? ON_DEMAND : presetKey(r.interval!)}
                        onChange={e => update(r.key, e.target.value === ON_DEMAND
                          ? { kind: 'onDemand' }
                          : { kind: 'accumulating', interval: PRESETS.find(p => presetKey(p.interval) === e.target.value)!.interval })}>
                        {PRESETS.map(p => <option key={presetKey(p.interval)} value={presetKey(p.interval)}>{p.label}</option>)}
                        <option value={ON_DEMAND}>לפי הצורך</option>
                      </select>}
                </div>
              ))}
            </section>
          )
        })}
        <section className="libg" style={{ '--c': CATS.other.color } as React.CSSProperties}>
          <h3><CatTile cat="other" />משימה משלי</h3>
          <input className="inp" id="custom-name" placeholder="למשל: ניקוי מרפסת" value={custom.name} maxLength={80}
            onChange={e => setCustom({ ...custom, name: e.target.value })} onKeyDown={e => { if (e.key === 'Enter') addCustom() }} />
          <div className="row">
            <select className="sel grow" aria-label="חדר" value={custom.category} onChange={e => setCustom({ ...custom, category: e.target.value as Category })}>
              {CAT_KEYS.map(c => <option key={c} value={c}>{CATS[c].name}</option>)}</select>
            <select className="sel grow" aria-label="תדירות" value={custom.preset} onChange={e => setCustom({ ...custom, preset: e.target.value })}>
              {PRESETS.map(p => <option key={presetKey(p.interval)} value={presetKey(p.interval)}>{p.label}</option>)}
              <option value={ON_DEMAND}>לפי הצורך</option></select>
          </div>
          <button className="btn2" onClick={addCustom}>+ הוספה לרשימה</button>
        </section>
      </div>
      <div className="obar">
        <span className="grow"><b>{chosen.length} משימות</b> <span className="sub inl">· כ־{hours(need)} בשבוע</span></span>
        <button className="btn" disabled={!chosen.length} onClick={() => { setStep(2); scrollTo(0, 0) }}>המשך</button>
      </div>
    </>
  )

  const total = days.reduce((s, d) => s + d.capacityMinutes, 0)
  const enough = total >= need
  return (
    <>
      <div className="steps" aria-hidden="true"><i className="on" /><i className="on" /></div>
      <div className="top"><div className="col">
        <span className="sub">שלב 2 מתוך 2</span>
        <h1>כמה זמן יש לך בכל יום?</h1>
        <span className="sub narrow">בערך, בדקות, ביום רגיל. המשימות שבחרת דורשות כ־{hours(need)} בשבוע. בימים עמוסים נכנסות רק משימות חובה ומשימות בימים קבועים.</span>
      </div></div>
      <div className="card days">
        {days.map((d, i) => (
          <div key={i} className="dayrow">
            <b className="dname">{DAY_NAMES[i]}</b>
            <label className="row"><span className="vh">דקות ביום {DAY_NAMES[i]}</span>
              <input className="inp num" type="number" min={0} max={600} step={5} id={'cap-' + i} value={d.capacityMinutes}
                onChange={e => setDays(days.map((x, j) => (j === i ? { ...x, capacityMinutes: Math.max(0, Math.min(600, +e.target.value || 0)) } : x)))} /> דקות</label>
            <button className="chip push" style={{ '--c': '#C2560F' } as React.CSSProperties} aria-pressed={d.isHeavy}
              aria-label={`יום ${DAYS[i]} עמוס`} onClick={() => setDays(days.map((x, j) => (j === i ? { ...x, isHeavy: !x.isHeavy } : x)))}>יום עמוס</button>
          </div>
        ))}
        <p className={enough ? 'ok-text' : 'warn-text'}>סך הכול {hours(total)} בשבוע{enough ? ' – מספיק למשימות שבחרת' : ' – פחות ממה שהמשימות דורשות. חלק מהן יידחו, או שכדאי להוסיף זמן או לרווח תדירויות.'}</p>
      </div>
      <div className="obar">
        <button className="btn2" onClick={() => setStep(1)}>חזרה</button>
        <span className="grow" />
        <button className="btn" disabled={busy} onClick={finish}>{busy ? 'רגע…' : 'יאללה, מתחילים'}</button>
      </div>
    </>
  )
}
