import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type Session = {
  id: string
  userAgent: string
  ipAddress: string
  createdAt: string
  lastSeenAt: string
  expiresAt: string
  isCurrent: boolean
}

type SecurityEvent = {
  id: string
  email: string
  ipAddress: string
  type: string
  details: string
  createdAt: string
}

type MfaSetup = { secret: string; otpauthUri: string }
const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'

class SecurityApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.status = status
  }
}

export function AccountSecurity({ token, onLogout }: {
  token: string
  onLogout: () => void
}) {
  const [sessions, setSessions] = useState<Session[]>([])
  const [events, setEvents] = useState<SecurityEvent[]>([])
  const [mfaEnabled, setMfaEnabled] = useState(false)
  const [mfaSetup, setMfaSetup] = useState<MfaSetup | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState(false)

  const request = useCallback(async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(`${apiUrl}${path}`, {
      ...init,
      credentials: 'include',
      headers: {
        Authorization: `Bearer ${token}`,
        'Content-Type': 'application/json',
        ...init?.headers,
      },
    })
    if (!response.ok) {
      const body = await response.json().catch(() => null)
      throw new SecurityApiError(
        body?.message ?? `Request failed (${response.status}).`,
        response.status)
    }
    if (response.status === 204)
      return undefined as T
    return response.json() as Promise<T>
  }, [token])

  const load = useCallback(async () => {
    try {
      const [nextSessions, mfa] = await Promise.all([
        request<Session[]>('/api/auth/sessions'),
        request<{ enabled: boolean }>('/api/auth/mfa/status'),
      ])
      setSessions(nextSessions)
      setMfaEnabled(mfa.enabled)
      try {
        setEvents(await request<SecurityEvent[]>('/api/auth/security-events?limit=20'))
      } catch (reason) {
        if (reason instanceof SecurityApiError && reason.status === 403)
          setEvents([])
        else
          throw reason
      }
      setError('')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load account security.')
    }
  }, [request])

  useEffect(() => { void load() }, [load])

  async function submit(
    event: FormEvent,
    action: () => Promise<void>,
    successMessage: string,
  ) {
    event.preventDefault()
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await action()
      setNotice(successMessage)
      await load()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The security action could not be completed.')
    } finally {
      setBusy(false)
    }
  }

  async function startMfa() {
    setError('')
    try {
      setMfaSetup(await request<MfaSetup>('/api/auth/mfa/setup', { method: 'POST' }))
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not start authenticator setup.')
    }
  }

  async function confirmMfa(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request('/api/auth/mfa/enable', {
        method: 'POST',
        body: JSON.stringify({ code: formValue(form, 'code') }),
      })
      setMfaSetup(null)
    }, 'Multi-factor authentication enabled.')
  }

  async function disableMfa(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request('/api/auth/mfa/disable', {
        method: 'POST',
        body: JSON.stringify({
          password: formValue(form, 'password'),
          code: formValue(form, 'code'),
        }),
      })
      form.reset()
    }, 'Multi-factor authentication disabled.')
  }

  async function changePassword(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request('/api/auth/password/change', {
        method: 'POST',
        body: JSON.stringify({
          currentPassword: formValue(form, 'currentPassword'),
          newPassword: formValue(form, 'newPassword'),
        }),
      })
      window.setTimeout(onLogout, 800)
    }, 'Password updated. You will be signed out on this device.')
  }

  async function revokeSession(session: Session) {
    setError('')
    try {
      await request(`/api/auth/sessions/${session.id}`, { method: 'DELETE' })
      if (session.isCurrent) {
        onLogout()
        return
      }
      setNotice('Session revoked.')
      await load()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not revoke the session.')
    }
  }

  return (
    <section className="security-page">
      <header className="security-intro">
        <div><p className="eyebrow">Account protection</p><h2>Security & sign-in</h2></div>
        <p>Manage your password, authenticator, and active FixPilot sessions.</p>
      </header>
      {error && <p className="form-error" role="alert">{error}</p>}
      {notice && <p className="security-notice" role="status">{notice}</p>}

      <div className="security-grid">
        <form className="security-card" onSubmit={(event) => void changePassword(event)}>
          <div><h3>Change password</h3><p>Use at least 12 characters with upper and lower case, a number, and a symbol.</p></div>
          <label>Current password<input name="currentPassword" type="password" autoComplete="current-password" required /></label>
          <label>New password<input name="newPassword" type="password" autoComplete="new-password" minLength={12} required /></label>
          <button className="primary-button" disabled={busy}>Update password</button>
        </form>

        <section className="security-card">
          <div><h3>Authenticator app</h3><p>Require a time-based one-time code when signing in.</p></div>
          <p className={mfaEnabled ? 'security-state enabled' : 'security-state'}>
            {mfaEnabled ? 'Multi-factor authentication is enabled.' : 'Multi-factor authentication is not enabled.'}
          </p>
          {!mfaEnabled && !mfaSetup && <button className="secondary-button" type="button" onClick={() => void startMfa()}>
            Set up authenticator
          </button>}
          {mfaSetup && <form onSubmit={(event) => void confirmMfa(event)}>
            <p>Add this key to your authenticator app, then enter its six-digit code.</p>
            <code className="mfa-secret">{mfaSetup.secret}</code>
            <a className="mfa-link" href={mfaSetup.otpauthUri}>Open authenticator app</a>
            <label>Authenticator code<input name="code" inputMode="numeric" pattern="[0-9]{6}" maxLength={6} required /></label>
            <button className="primary-button" disabled={busy}>Confirm setup</button>
          </form>}
          {mfaEnabled && <form onSubmit={(event) => void disableMfa(event)}>
            <label>Password<input name="password" type="password" autoComplete="current-password" required /></label>
            <label>Authenticator code<input name="code" inputMode="numeric" pattern="[0-9]{6}" maxLength={6} required /></label>
            <button className="secondary-button" disabled={busy}>Disable authenticator</button>
          </form>}
        </section>
      </div>

      <section className="security-card">
        <div className="security-section-heading"><div><h3>Active sessions</h3><p>Sign out any device you no longer use.</p></div>
          <button className="secondary-button" type="button" onClick={() => void load()}>Refresh</button></div>
        <div className="security-sessions">
          {sessions.length === 0 && <p>No active sessions found.</p>}
          {sessions.map((session) => <article key={session.id}>
            <div><strong>{session.isCurrent ? 'This device' : session.userAgent || 'Unknown device'}</strong>
              <small>{session.ipAddress || 'IP unavailable'} · last active {new Date(session.lastSeenAt).toLocaleString()}</small>
              <small>Expires {new Date(session.expiresAt).toLocaleString()}</small></div>
            <button className="secondary-button" type="button" onClick={() => void revokeSession(session)}>
              {session.isCurrent ? 'Sign out' : 'Revoke'}
            </button>
          </article>)}
        </div>
      </section>

      {events.length > 0 && <section className="security-card">
        <div><h3>Recent security activity</h3><p>Organization sign-in and security changes.</p></div>
        <div className="security-sessions">
          {events.map((item) => <article key={item.id}>
            <div><strong>{item.type} · {item.email}</strong><small>{item.details}</small>
              <small>{item.ipAddress || 'IP unavailable'} · {new Date(item.createdAt).toLocaleString()}</small></div>
          </article>)}
        </div>
      </section>}
    </section>
  )
}

function formValue(form: HTMLFormElement, name: string): string {
  return String(new FormData(form).get(name) ?? '').trim()
}
