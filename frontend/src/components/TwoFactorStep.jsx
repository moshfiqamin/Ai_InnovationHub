// ============================================================
// MODULE : M1 — Authentication / Security (CSE447)
// LAYER  : View (MVC: V)
// PURPOSE: The second login step, shared by Login and Register.
//   First time : shows a QR code to scan with an authenticator app
//   Afterwards : asks only for the current 6-digit code
// PRIVACY: the QR code is drawn in the browser; the secret is never
//          sent to an outside QR service.
// ============================================================
import { useEffect, useState } from 'react'
import QRCode from 'qrcode'
import { useAuth } from '../context/AuthContext'
import { describeError } from '../services/api'
import Banner from './Banner'

export default function TwoFactorStep({ challenge, onDone, onBack }) {
  const { verifyCode } = useAuth()
  const [qr, setQr] = useState('')
  const [code, setCode] = useState('')
  const [error, setError] = useState('')
  const [submitting, setSubmitting] = useState(false)

  useEffect(() => {
    if (!challenge.otpAuthUri) return
    QRCode.toDataURL(challenge.otpAuthUri, { width: 200, margin: 1 })
      .then(setQr)
      .catch(() => setQr(''))   // the key below can still be typed in
  }, [challenge.otpAuthUri])

  async function handleSubmit(e) {
    e.preventDefault()
    if (code.length !== 6) { setError('Enter the 6-digit code from your authenticator app.'); return }

    setSubmitting(true)
    setError('')
    try {
      await verifyCode(challenge.challengeToken, code)
      onDone()
    } catch (err) {
      setError(describeError(err, 'That code could not be checked. Please try again.'))
      setCode('')
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div>
      <h1 className="text-3xl font-extrabold text-slate-900 mb-1">
        {challenge.setupRequired ? 'Set up two-step login' : 'Enter your code'}
      </h1>
      <p className="text-slate-500 mb-8">
        {challenge.setupRequired
          ? 'Scan this with Google Authenticator, Microsoft Authenticator or a similar app.'
          : 'Open your authenticator app and enter the code for AI Innovation Hub.'}
      </p>

      <Banner>{error}</Banner>

      {challenge.setupRequired && (
        <div className="card mb-6 text-center">
          {qr && <img src={qr} width={200} height={200} alt="QR code for your authenticator app" className="mx-auto mb-4" />}
          <p className="text-xs text-slate-500 mb-1">Can’t scan it? Enter this key in the app:</p>
          <code className="text-sm font-semibold text-slate-800 break-all">
            {challenge.secret.match(/.{1,4}/g).join(' ')}
          </code>
        </div>
      )}

      <form onSubmit={handleSubmit} className="space-y-5">
        <div>
          <label htmlFor="code" className="label-text">6-digit code</label>
          <input id="code" value={code} autoFocus inputMode="numeric" autoComplete="one-time-code"
            onChange={(e) => { setCode(e.target.value.replace(/\D/g, '').slice(0, 6)); setError('') }}
            className="input-field text-center text-2xl tracking-[0.4em]" placeholder="000000" />
        </div>
        <button type="submit" disabled={submitting} className="btn-primary w-full">
          {submitting ? 'Checking…' : 'Verify and sign in'}
        </button>
      </form>

      <button type="button" onClick={onBack} className="mt-6 text-sm text-brand-600 font-semibold hover:underline">
        ← Back
      </button>
    </div>
  )
}
