import { useEffect, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { api, ApiError } from './api'
import { Auth } from './pages/Auth'
import { Onboarding } from './pages/Onboarding'
import { Today } from './pages/Today'
import { Tasks } from './pages/Tasks'
import { Settings } from './pages/Settings'

type View = 'today' | 'tasks' | 'settings'
const VIEWS: { id: View; label: string }[] = [
  { id: 'today', label: 'היום' }, { id: 'tasks', label: 'משימות' }, { id: 'settings', label: 'הגדרות' }
]
const fromHash = (): View => (VIEWS.find(v => '#' + v.id === location.hash)?.id ?? 'today')

export function App() {
  const me = useQuery({ queryKey: ['me'], queryFn: api.me })
  const [view, setView] = useState<View>(fromHash)

  useEffect(() => {
    const on = () => setView(fromHash())
    addEventListener('hashchange', on)
    return () => removeEventListener('hashchange', on)
  }, [])

  const go = (v: View) => { location.hash = v; setView(v); scrollTo(0, 0) }

  let body
  if (me.isPending) body = <div className="empty">טוען…</div>
  else if (me.error instanceof ApiError && me.error.status === 401) body = <Auth />
  else if (me.isError) body = <div className="card empty">לא הצלחנו להתחבר לשרת. בדקו את החיבור ונסו לרענן.</div>
  else if (!me.data.household.isOnboarded) body = <Onboarding me={me.data} />
  else body = view === 'today' ? <Today me={me.data} /> : view === 'tasks' ? <Tasks me={me.data} /> : <Settings me={me.data} />

  const showNav = me.data?.household.isOnboarded

  return (
    <>
      <header>
        <div className="hd">
          <div className="logo">
            <i><svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="#fff" strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M3 11l9-7 9 7M5 9.5V20h14V9.5M9.5 14.5l2 2 3.5-4" /></svg></i>
            סדר בבית
          </div>
          {showNav && (
            <nav aria-label="ניווט">
              {VIEWS.map(v => (
                <button key={v.id} aria-current={view === v.id ? 'page' : undefined} onClick={() => go(v.id)}>{v.label}</button>
              ))}
            </nav>
          )}
        </div>
      </header>
      <main>{body}</main>
      <div className="toast" id="toast" role="status" hidden />
    </>
  )
}
