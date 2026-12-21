import { useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { api } from '../api'

export function Auth() {
  const qc = useQueryClient()
  const invite = new URLSearchParams(location.search).get('invite') ?? ''
  const [mode, setMode] = useState<'login' | 'register'>(invite ? 'register' : 'login')
  const [f, setF] = useState({ email: '', password: '', displayName: '', householdName: '', inviteCode: invite })
  const [err, setErr] = useState('')
  const [busy, setBusy] = useState(false)
  const set = (k: keyof typeof f) => (e: React.ChangeEvent<HTMLInputElement>) => setF({ ...f, [k]: e.target.value })

  async function submit(e: FormEvent) {
    e.preventDefault()
    setErr(''); setBusy(true)
    try {
      if (mode === 'login') await api.login({ email: f.email, password: f.password })
      else await api.register({ ...f, inviteCode: f.inviteCode || undefined })
      if (invite) history.replaceState(null, '', '/')
      await qc.invalidateQueries()
    } catch (x) {
      setErr((x as Error).message)
    } finally { setBusy(false) }
  }

  return (
    <div className="auth">
      <div className="auth-intro">
        <h1>הבית זוכר בשבילך</h1>
        <p className="sub lg">מגדירים פעם אחת מה צריך לקרות בבית ובאיזו תדירות, וכל יום מקבלים רק את מה שהגיע זמנו, בהתאם לזמן ולכוח שיש.</p>
      </div>
      <form className="card auth-form" onSubmit={submit}>
        <div className="chips" role="tablist">
          <button type="button" role="tab" className="chip" aria-pressed={mode === 'login'} onClick={() => setMode('login')}>כניסה</button>
          <button type="button" role="tab" className="chip" aria-pressed={mode === 'register'} onClick={() => setMode('register')}>הרשמה</button>
        </div>
        {mode === 'register' && (
          <label className="fl"><span>איך לקרוא לך?</span>
            <input className="inp" id="displayName" required maxLength={40} value={f.displayName} onChange={set('displayName')} autoComplete="given-name" /></label>
        )}
        <label className="fl"><span>אימייל</span>
          <input className="inp" id="email" type="email" required dir="ltr" value={f.email} onChange={set('email')} autoComplete="email" /></label>
        <label className="fl"><span>סיסמה</span>
          <input className="inp" id="password" type="password" required minLength={8} dir="ltr" value={f.password} onChange={set('password')}
            autoComplete={mode === 'login' ? 'current-password' : 'new-password'} />
          {mode === 'register' && <span className="sub sm">לפחות 8 תווים</span>}</label>
        {mode === 'register' && !f.inviteCode && (
          <label className="fl"><span>שם משק הבית</span>
            <input className="inp" id="householdName" required maxLength={60} placeholder="למשל: בית כהן" value={f.householdName} onChange={set('householdName')} /></label>
        )}
        {mode === 'register' && f.inviteCode && <p className="sub">מצטרפים למשק בית קיים בעזרת הזמנה.</p>}
        {err && <p className="err" role="alert">{err}</p>}
        <button className="btn" disabled={busy}>{busy ? 'רגע…' : mode === 'login' ? 'כניסה' : 'יצירת חשבון'}</button>
      </form>
    </div>
  )
}
