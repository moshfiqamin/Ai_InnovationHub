// ============================================================
// MODULE : Security (CSE447) — Key Management
// LAYER  : View (MVC: V), shown inside the Admin page
// PURPOSE: Lists key versions and lets an administrator rotate them.
// ============================================================
import { useEffect, useState } from 'react'
import { keyApi } from '../services/moduleApi'
import { describeError } from '../services/api'
import Banner from './Banner'

const LABELS = {
  UserData: 'User information',
  PostData: 'Posts and comments',
  FileData: 'Uploaded files',
  EmailIndex: 'Lookup fingerprints',
  Integrity: 'Integrity tags',
  Session: 'Login sessions',
}

export default function KeyManagement() {
  const [keys, setKeys] = useState([])
  const [rotating, setRotating] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  async function load() {
    try { setKeys(await keyApi.list()) }
    catch (err) { setError(describeError(err, 'Could not load the keys.')) }
  }
  useEffect(() => { load() }, [])

  async function rotate(purpose) {
    if (!window.confirm(`Create a new key for "${LABELS[purpose]}" and re-encrypt its data?`)) return
    setRotating(purpose); setError(''); setNotice('')
    try {
      const r = await keyApi.rotate(purpose)
      setNotice(`${LABELS[purpose]} now uses key version ${r.version}. ${r.updated} values were re-encrypted.`)
      await load()
    } catch (err) { setError(describeError(err, 'Could not rotate that key.')) }
    finally { setRotating('') }
  }

  return (
    <div className="card">
      <h2 className="font-bold text-slate-900 mb-1">Encryption keys</h2>
      <p className="text-xs text-slate-500 mb-5">
        Rotating a key re-encrypts existing data. Retired versions are kept so older backups stay readable.
      </p>
      <Banner tone="success">{notice}</Banner>
      <Banner>{error}</Banner>

      <ul className="divide-y divide-slate-100">
        {keys.map(k => (
          <li key={`${k.purpose}-${k.version}`} className="flex flex-wrap items-center gap-3 py-3 first:pt-0 last:pb-0">
            <div className="flex-1 min-w-[180px]">
              <div className="text-sm font-semibold text-slate-900">{LABELS[k.purpose] ?? k.purpose}</div>
              <div className="text-xs text-slate-500">
                {k.algorithm} · version {k.version} · created {new Date(k.createdAt).toLocaleDateString()}
              </div>
            </div>
            <span className={`text-[10px] font-bold uppercase px-2 py-0.5 rounded-full ${
              k.status === 'Active' ? 'bg-emerald-100 text-emerald-700' : 'bg-slate-100 text-slate-600'}`}>
              {k.status}
            </span>
            {k.status === 'Active' && k.algorithm !== 'HMAC' && (
              <button onClick={() => rotate(k.purpose)} disabled={rotating !== ''}
                className="btn-ghost min-h-[44px] !py-2 !px-4 text-sm">
                {rotating === k.purpose ? 'Rotating…' : 'Rotate'}
              </button>
            )}
          </li>
        ))}
      </ul>
    </div>
  )
}
