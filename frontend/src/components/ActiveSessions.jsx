// ============================================================
// MODULE : Security (CSE447) — Session management
// LAYER  : View (MVC: V), shown on your own profile
// PURPOSE: Lists the browsers you are signed in on and lets you end
//          any of them, for example after using a shared computer.
// ============================================================
import { useEffect, useState } from 'react'
import { sessionApi } from '../services/moduleApi'
import { describeError } from '../services/api'
import Banner from './Banner'

export default function ActiveSessions() {
  const [sessions, setSessions] = useState([])
  const [error, setError] = useState('')

  async function load() {
    try { setSessions(await sessionApi.list()) }
    catch (err) { setError(describeError(err, 'Could not load your sessions.')) }
  }
  useEffect(() => { load() }, [])

  async function end(id) {
    setError('')
    try { await sessionApi.end(id) }
    catch (err) { setError(describeError(err, 'Could not end that session.')) }
    await load()
  }

  return (
    <section className="card mt-6">
      <h2 className="font-bold text-slate-900 mb-1">Where you are signed in</h2>
      <p className="text-sm text-slate-600 mb-4">
        You are signed out after 20 minutes without activity, and after 8 hours in any case.
      </p>
      <Banner>{error}</Banner>
      <ul className="divide-y divide-slate-100">
        {sessions.map(s => (
          <li key={s.id} className="flex flex-wrap items-center gap-3 py-3">
            <div className="flex-1 min-w-[180px]">
              <div className="text-sm font-semibold text-slate-900">{s.device}</div>
              <div className="text-sm text-slate-600">Signed in {new Date(s.createdAt).toLocaleString()}</div>
            </div>
            {s.current
              ? <span className="text-sm font-semibold text-emerald-700">This browser</span>
              : <button onClick={() => end(s.id)} className="btn-ghost min-h-[44px] !py-2 !px-4 text-sm">Sign out</button>}
          </li>
        ))}
      </ul>
    </section>
  )
}
