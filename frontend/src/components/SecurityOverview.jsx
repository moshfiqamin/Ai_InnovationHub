// ============================================================
// MODULE : Security (CSE447) — requirements 7 to 11
// LAYER  : View (MVC: V), shown inside the Admin page
// PURPOSE: Runs an integrity check over all stored data, and shows which
//          algorithm protects what and what each role may do. Everything
//          here comes from the server's own rules, not from a copy.
// ============================================================
import { useEffect, useState } from 'react'
import { securityApi } from '../services/moduleApi'
import { describeError } from '../services/api'
import Banner from './Banner'

export default function SecurityOverview() {
  const [overview, setOverview] = useState(null)
  const [result, setResult] = useState(null)
  const [scanning, setScanning] = useState(false)
  const [error, setError] = useState('')

  useEffect(() => {
    securityApi.overview().then(setOverview)
      .catch(err => setError(describeError(err, 'Could not load the security overview.')))
  }, [])

  async function scan() {
    setScanning(true); setError(''); setResult(null)
    try { setResult(await securityApi.scan()) }
    catch (err) { setError(describeError(err, 'The check could not be completed.')) }
    finally { setScanning(false) }
  }

  return (
    <div className="space-y-6">
      <Banner>{error}</Banner>

      {/* ================= INTEGRITY ================= */}
      <section className="card">
        <h2 className="font-bold text-slate-900 mb-1">Data integrity</h2>
        <p className="text-sm text-slate-600 mb-4">
          Checks the HMAC tag of every protected row and uploaded file. A mismatch means it was changed outside this application.
        </p>
        <button onClick={scan} disabled={scanning} className="btn-primary min-h-[44px] !py-2 text-sm">
          {scanning ? 'Checking…' : 'Check all data'}
        </button>

        {result && result.problems.length === 0 && (
          <Banner tone="success" className="mt-4 !mb-0">
            No changes found. {result.rows} rows and {result.files} files checked.
          </Banner>
        )}
        {result && result.problems.length > 0 && (
          <>
            <Banner className="mt-4">
              {result.problems.length} of {result.rows + result.files} items failed the check.
            </Banner>
            <ul className="divide-y divide-slate-100">
              {result.problems.map(p => (
                <li key={`${p.table}-${p.id}`} className="py-3">
                  <div className="text-sm font-semibold text-slate-900">{p.table}</div>
                  <div className="text-sm text-slate-700">{p.detail}</div>
                  <div className="text-xs text-slate-600 break-all">{p.id}</div>
                </li>
              ))}
            </ul>
          </>
        )}
      </section>

      {overview && (
        <>
          {/* ================= ALGORITHMS ================= */}
          <section className="card">
            <h2 className="font-bold text-slate-900 mb-4">Algorithms</h2>
            <ul className="divide-y divide-slate-100">
              {overview.algorithms.map(a => (
                <li key={a.purpose} className="flex gap-4 py-3">
                  <span className="w-14 shrink-0 text-sm font-bold text-brand-700">{a.algorithm}</span>
                  <span className="text-sm text-slate-700">{a.protects}</span>
                </li>
              ))}
            </ul>
          </section>

          {/* ================= PROTECTED DATA ================= */}
          <section className="card">
            <h2 className="font-bold text-slate-900 mb-1">Protected data</h2>
            <p className="text-sm text-slate-600 mb-4">
              Every table below also carries an integrity tag covering its owner, status and role columns.
            </p>
            <ul className="divide-y divide-slate-100">
              {overview.tables.map(t => (
                <li key={t.name} className="py-3">
                  <div className="text-sm font-semibold text-slate-900">{t.name}</div>
                  <div className="text-sm text-slate-600 break-words">
                    {t.encrypted.length > 0 ? `${t.algorithm}: ${t.encrypted.join(', ')}` : `Integrity tag only: ${t.sealed.join(', ')}`}
                  </div>
                </li>
              ))}
            </ul>
          </section>

          {/* ================= ROLES ================= */}
          <section className="card">
            <h2 className="font-bold text-slate-900 mb-4">What each role may do</h2>
            <ul className="divide-y divide-slate-100">
              {overview.roles.map(r => (
                <li key={r.role} className="flex flex-wrap gap-x-4 gap-y-1 py-3">
                  <span className="w-28 shrink-0 text-sm font-semibold text-slate-900">{r.role}</span>
                  <span className="flex-1 min-w-[200px] text-sm text-slate-600">
                    {r.permissions.length > 0
                      ? r.permissions.map(p => p.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase()).join(', ')
                      : 'own content only'}
                  </span>
                </li>
              ))}
            </ul>
          </section>
        </>
      )}
    </div>
  )
}
