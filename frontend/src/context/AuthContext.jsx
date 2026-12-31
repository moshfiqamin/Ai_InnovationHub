// ============================================================
// MODULE : M1 — Authentication
// LAYER  : View support (MVC: V) — shared client state
// PURPOSE: Holds the logged-in user for the whole app. Exposes
//          register / login / logout and restores the session
//          after a page refresh.
// NOTE   : Per the CSE470 guide, login/registration are NOT counted
//          among the 20 features — this is supporting infrastructure.
// ============================================================
import { createContext, useContext, useState, useEffect } from 'react'
import api, { setCsrfToken } from '../services/api'

const AuthContext = createContext(null)

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null)      // current user object, null = logged out
  const [loading, setLoading] = useState(true) // true while we restore a saved session

  // ---- RESTORE SESSION ON APP START ------------------------
  // The session is an HttpOnly cookie, so ask the server who is signed
  // in. Nothing about the session is stored where a script could read it.
  useEffect(() => {
    // Remove tokens left behind by versions that used localStorage.
    localStorage.removeItem('aih_token')
    localStorage.removeItem('aih_user')

    api.get('/auth/me')
      .then(({ data }) => startSession(data))
      .catch(() => setUser(null))
      .finally(() => setLoading(false))
  }, [])

  function startSession(data) {
    setCsrfToken(data.csrfToken)
    setUser(data.user)
  }

  // ---- REGISTER --------------------------------------------
  // Creates the account and returns the 2FA challenge. The user is not
  // signed in until verifyCode succeeds.
  async function register(fullName, email, password, role, phone) {
    const { data } = await api.post('/auth/register', {
      fullName, email, password, role, phone: phone || null,
    })
    return data
  }

  // ---- LOGIN -----------------------------------------------
  // Step 1: checks the password and returns the 2FA challenge.
  async function login(email, password) {
    const { data } = await api.post('/auth/login', { email, password })
    return data
  }

  // Step 2: checks the 6-digit code. Only this starts a session.
  async function verifyCode(challengeToken, code) {
    const { data } = await api.post('/auth/2fa/verify', { challengeToken, code })
    startSession(data)
    return data
  }

  // ---- LOGOUT ----------------------------------------------
  // The server deletes the session, so the cookie stops working even if
  // someone copied it. Returns false if the server could not be reached:
  // the session is then still alive, and the user must know.
  async function logout() {
    try { await api.post('/auth/logout') }
    catch (err) { if (err.response?.status !== 401) return false }
    setCsrfToken('')
    setUser(null)
    return true
  }

  const value = { user, loading, register, login, verifyCode, logout, isAuthenticated: !!user }
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

// Convenience hook so pages can call useAuth() instead of useContext(AuthContext)
export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside <AuthProvider>')
  return ctx
}
