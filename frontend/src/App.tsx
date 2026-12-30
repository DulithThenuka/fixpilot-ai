import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { OrganizationAdmin } from './OrganizationAdmin'
import { CustomerCrm } from './CustomerCrm'
import { AccountSecurity } from './AccountSecurity'
import { AccountServiceInsights } from './AccountServiceInsights'
import './App.css'

type AuthUser = {
  id: string
  name: string
  email: string
  role: string
  organizationId: string
  organizationName: string
  organizationSlug: string
}

type AuthWorkspace = {
  organizationId: string
  organizationName: string
  organizationSlug: string
  role: string
}

type AuthSession = {
  token: string
  user: AuthUser
  workspaces: AuthWorkspace[]
}

type Dashboard = {
  totalRequests: number
  openRequests: number
  activeRequests: number
  completedRequests: number
  criticalRequests: number
  availableTechnicians: number
  customerCount: number
}

type Customer = {
  id: string
  name: string
  email: string | null
  phone: string | null
  address: string
}

type CustomerPage = { items: Customer[] }

type Technician = {
  id: string
  name: string
  email: string
  phone: string
  skills: string
  isAvailable: boolean
}

type ServiceRequest = {
  id: string
  reference: string
  title: string
  description: string
  category: string
  requestType?: string
  source?: string
  severity?: string
  classificationMethod?: string
  duplicateOfRequestId?: string | null
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  aiSummary: string
  aiConfidence: number | null
  responseDueAt?: string | null
  resolutionDueAt?: string | null
  firstRespondedAt?: string | null
  resolvedAt?: string | null
  escalationLevel?: number
  slaPausedAt?: string | null
  slaPauseReason?: string | null
  slaPausedMinutes?: number
  resolutionSummary: string | null
  customer: { id: string; name: string } | null
  assignedTechnician: { id: string; name: string } | null
}

type RequestComment = {
  id: string
  authorName: string
  authorRole: string
  body: string
  customerVisible: boolean
  createdAt: string
}

type RequestAttachment = {
  id: string
  fileName: string
  contentType: string
  sizeBytes: number
  createdAt: string
}

type DuplicateSuggestion = {
  id: string
  reference: string
  title: string
  category: string
  similarity: number
  status: string
  createdAt: string
}

type AssignmentSuggestion = {
  technicianId: string
  technicianName: string
  isAvailable: boolean
  skillMatchCount: number
  openWorkOrderCount: number
}

type SlaEvent = {
  type: string
  details: string
  escalationLevel: number
  createdAt: string
}

type RequestActivity = {
  id: string
  type: string
  actorName: string
  actorRole: string
  message: string
  isCustomerVisible: boolean
  minutesWorked: number | null
  fromStatus: string | null
  toStatus: string | null
  createdAt: string
}

type TechnicianWorkOrder = {
  id: string
  reference: string
  title: string
  description: string
  category: string
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  customer: string | null
  resolutionSummary: string | null
}

const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'

function App() {
  const [token, setToken] = useState(() => localStorage.getItem('fixpilot_token') ?? '')
  const [user, setUser] = useState<AuthUser | null>(() => {
    const saved = localStorage.getItem('fixpilot_user')
    return saved ? JSON.parse(saved) : null
  })
  const [workspaces, setWorkspaces] = useState<AuthWorkspace[]>(() => {
    const saved = localStorage.getItem('fixpilot_workspaces')
    return saved ? JSON.parse(saved) : []
  })
  const [loginError, setLoginError] = useState('')

  function applySession(session: AuthSession) {
    localStorage.setItem('fixpilot_token', session.token)
    localStorage.setItem('fixpilot_user', JSON.stringify(session.user))
    localStorage.setItem('fixpilot_workspaces', JSON.stringify(session.workspaces))
    setToken(session.token)
    setUser(session.user)
    setWorkspaces(session.workspaces)
  }

  function clearLocalSession() {
    localStorage.removeItem('fixpilot_token')
    localStorage.removeItem('fixpilot_user')
    localStorage.removeItem('fixpilot_workspaces')
    setToken('')
    setUser(null)
    setWorkspaces([])
  }

  async function signOut() {
    const currentToken = localStorage.getItem('fixpilot_token')
    if (currentToken) {
      try {
        const response = await fetch(`${apiUrl}/api/auth/logout`, {
          method: 'POST',
          credentials: 'include',
          headers: { Authorization: `Bearer ${currentToken}` },
        })
        if (!response.ok && response.status !== 401)
          setLoginError('Signed out here, but the server could not revoke this session.')
      } catch {
        setLoginError('Signed out here. The server could not be reached to revoke this session.')
      }
    }
    clearLocalSession()
  }

  useEffect(() => {
    let active = true
    void fetch(`${apiUrl}/api/auth/refresh`, {
      method: 'POST',
      credentials: 'include',
      headers: { 'Content-Type': 'application/json' },
    }).then(async (response) => {
      if (response.ok && active) {
        applySession(await response.json() as AuthSession)
      } else if (response.status === 401 && active && localStorage.getItem('fixpilot_token')) {
        clearLocalSession()
      } else if (!response.ok && active && localStorage.getItem('fixpilot_token')) {
        setLoginError(`Could not restore your sign-in session (HTTP ${response.status}).`)
      }
    }).catch(() => {
      if (active && !localStorage.getItem('fixpilot_token'))
        setLoginError('Could not reach the API to restore your sign-in session.')
    })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!token)
      return
    const timer = window.setInterval(() => {
      void fetch(`${apiUrl}/api/auth/refresh`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
      }).then(async (response) => {
        if (response.ok) {
          applySession(await response.json() as AuthSession)
        } else if (response.status === 401) {
          clearLocalSession()
          setLoginError('Your sign-in session expired. Please sign in again.')
        } else if (!response.ok) {
          setLoginError(`Could not refresh your sign-in session (HTTP ${response.status}).`)
        }
      }).catch(() => setLoginError('Could not refresh your sign-in session. Check your connection.'))
    }, 10 * 60 * 1000)
    return () => window.clearInterval(timer)
  }, [token])

  if (!token || !user) {
    return <Login onSuccess={applySession} error={loginError} setError={setLoginError} />
  }

  if (user.role === 'Customer') {
    return <CustomerPortal user={user} token={token} workspaces={workspaces}
      onSessionChanged={applySession} onLogout={signOut} />
  }

  if (user.role === 'Technician') {
    return <TechnicianPortal user={user} token={token} workspaces={workspaces}
      onSessionChanged={applySession} onLogout={signOut} />
  }

  return <Workspace user={user} token={token} workspaces={workspaces}
    onSessionChanged={applySession}
    onOrganizationChanged={(profile) => {
      const updatedUser = { ...user, organizationName: profile.name, organizationSlug: profile.slug }
      const updatedWorkspaces = workspaces.map((workspace) =>
        workspace.organizationId === profile.id
          ? { ...workspace, organizationName: profile.name, organizationSlug: profile.slug }
          : workspace)
      localStorage.setItem('fixpilot_user', JSON.stringify(updatedUser))
      localStorage.setItem('fixpilot_workspaces', JSON.stringify(updatedWorkspaces))
      setUser(updatedUser)
      setWorkspaces(updatedWorkspaces)
    }}
    onLogout={signOut} />
}

function Login({ onSuccess, error, setError }: {
  onSuccess: (session: AuthSession) => void
  error: string
  setError: (message: string) => void
}) {
  const inviteFromUrl = new URLSearchParams(window.location.search).get('invite') ?? ''
  const actionTokenFromUrl = new URLSearchParams(window.location.search).get('token') ?? ''
  const initialMode = window.location.pathname === '/verify-email' ? 'verify'
    : window.location.pathname === '/reset-password' ? 'reset'
    : inviteFromUrl ? 'invite' : 'login'
  const [mode, setMode] = useState<'login' | 'register' | 'invite' | 'forgot' | 'verify' | 'reset'>(initialMode)
  const [email, setEmail] = useState('admin@fixpilot.ai')
  const [password, setPassword] = useState('demo123')
  const [inviteToken, setInviteToken] = useState(inviteFromUrl)
  const [actionToken, setActionToken] = useState(actionTokenFromUrl)
  const [mfaCode, setMfaCode] = useState('')
  const [mfaRequired, setMfaRequired] = useState(false)
  const [verificationRequired, setVerificationRequired] = useState(false)
  const [ownerName, setOwnerName] = useState('')
  const [organizationName, setOrganizationName] = useState('')
  const [organizationSlug, setOrganizationSlug] = useState('')
  const [businessType, setBusinessType] = useState('')
  const [contactEmail, setContactEmail] = useState('')
  const [phone, setPhone] = useState('')
  const [address, setAddress] = useState('')
  const [timeZoneId, setTimeZoneId] = useState('Asia/Colombo')
  const [loading, setLoading] = useState(false)
  const [notice, setNotice] = useState('')
  const [actionLink, setActionLink] = useState('')

  async function submit(event: FormEvent) {
    event.preventDefault()
    setLoading(true)
    setError('')
    try {
      const endpoints = {
        login: '/api/auth/login',
        register: '/api/organization/register',
        invite: '/api/auth/accept-invitation',
        forgot: '/api/auth/password/forgot',
        verify: '/api/auth/email/verify',
        reset: '/api/auth/password/reset',
      } as const
      const endpoint = endpoints[mode]
      const body = mode === 'login'
        ? { email, password, ...(mfaCode ? { mfaCode } : {}) }
        : mode === 'register'
          ? { name: organizationName, slug: organizationSlug, businessType, contactEmail: contactEmail || null, phone, address, timeZoneId, ownerName, ownerEmail: email, password }
          : mode === 'invite'
            ? { token: inviteToken, name: ownerName, password }
            : mode === 'forgot'
              ? { email }
              : mode === 'verify'
                ? { token: actionToken }
                : { token: actionToken, newPassword: password }
      const response = await fetch(`${apiUrl}${endpoint}`, {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok) {
        if (mode === 'login' && result?.code === 'mfa_required')
          setMfaRequired(true)
        if (mode === 'login' && result?.code === 'email_verification_required')
          setVerificationRequired(true)
        throw new Error(result?.message ?? (mode === 'login' ? 'Invalid email or password.' : 'The request could not be completed.'))
      }

      if (mode === 'register' || mode === 'forgot') {
        setNotice(result?.message ?? 'If the account is eligible, an action link will be sent.')
        setActionLink(result?.previewLink ?? '')
        if (mode === 'register')
          setMode('login')
        return
      }
      if (mode === 'verify' || mode === 'reset') {
        setNotice(result?.message ?? 'Your request was completed.')
        setMode('login')
        setPassword('')
        setActionToken('')
        window.history.replaceState(null, '', '/')
        return
      }

      onSuccess(result as AuthSession)
      window.history.replaceState(null, '', '/')
    } catch (reason) {
      setError(reason instanceof TypeError
        ? 'Cannot reach the FixPilot API. Start the app services with "docker compose up --build", then try again.'
        : reason instanceof Error ? reason.message : 'Unable to sign in')
    } finally {
      setLoading(false)
    }
  }

  async function resendVerification() {
    setLoading(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/auth/email/resend-verification`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not resend the verification link.')
      setNotice(result?.message ?? 'If verification is needed, a link will be sent.')
      setActionLink(result?.previewLink ?? '')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not resend the verification link.')
    } finally {
      setLoading(false)
    }
  }

  const title = mode === 'login' ? 'Sign in to your workspace'
    : mode === 'register' ? 'Create your organization'
    : mode === 'invite' ? 'Accept your invitation'
    : mode === 'forgot' ? 'Reset your password'
    : mode === 'verify' ? 'Verify your email address'
    : 'Choose a new password'

  return (
    <main className="login-page">
      <section className="login-brand">
        <div className="brand-lockup"><span className="brand-mark">FP</span><strong>FixPilot AI</strong></div>
        <div className="login-message">
          <p className="eyebrow">FIELD SERVICE OPERATIONS</p>
          <h1>From first report to final sign-off.</h1>
          <p>One clear path from customer request through technician work to manager approval.</p>
        </div>
        <ol className="service-flow" aria-label="Service request workflow">
          <li><span>01</span><strong>Request</strong><small>Capture the issue</small></li>
          <li><span>02</span><strong>Assign</strong><small>Match a technician</small></li>
          <li><span>03</span><strong>Review</strong><small>Approve the work</small></li>
        </ol>
      </section>
      <section className="login-panel">
        <form className="login-form" onSubmit={submit}>
          <p className="eyebrow">{mode === 'login' ? 'Welcome back' : mode === 'register' ? 'New workspace' : mode === 'invite' ? 'Team invitation' : 'Account security'}</p>
          <h2>{title}</h2>
          {notice && <p className="auth-notice" role="status">{notice}</p>}
          {actionLink && <p className="auth-action-link" role="status">
            Development action link: <a href={actionLink}>{actionLink}</a>
          </p>}
          {mode === 'register' && <>
            <label>Organization name<input value={organizationName} onChange={(event) => setOrganizationName(event.target.value)} required minLength={2} maxLength={200} /></label>
            <label>Workspace slug<input value={organizationSlug} onChange={(event) => setOrganizationSlug(event.target.value)} maxLength={100} placeholder="Generated from organization name" /></label>
            <label>Business type<input value={businessType} onChange={(event) => setBusinessType(event.target.value)} maxLength={120} /></label>
            <label>Contact email<input type="email" value={contactEmail} onChange={(event) => setContactEmail(event.target.value)} /></label>
            <label>Phone<input value={phone} onChange={(event) => setPhone(event.target.value)} maxLength={50} /></label>
            <label>Business address<input value={address} onChange={(event) => setAddress(event.target.value)} maxLength={500} /></label>
            <label>Time zone<input value={timeZoneId} onChange={(event) => setTimeZoneId(event.target.value)} required maxLength={100} /></label>
          </>}
          {mode !== 'login' && mode !== 'invite' &&
            <label>Your name<input value={ownerName} onChange={(event) => setOwnerName(event.target.value)} required minLength={2} maxLength={200} /></label>}
          {mode === 'invite' && <>
            <label>Invitation token<input value={inviteToken} onChange={(event) => setInviteToken(event.target.value)} required minLength={20} /></label>
            <label>Your name<input value={ownerName} onChange={(event) => setOwnerName(event.target.value)} required minLength={2} maxLength={200} /></label>
          </>}
          {(mode === 'login' || mode === 'register' || mode === 'forgot') &&
            <label>Email address<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>}
          {mode === 'invite' && <label>Existing account email<input value="Uses the email on the invitation" readOnly /></label>}
          {(mode === 'login' || mode === 'register' || mode === 'invite' || mode === 'reset') &&
            <label>{mode === 'reset' ? 'New password' : 'Password'}
              <input type="password" value={password} onChange={(event) => setPassword(event.target.value)} required minLength={mode === 'login' ? undefined : 12} autoComplete={mode === 'login' ? 'current-password' : 'new-password'} />
            </label>}
          {mode === 'verify' && <p>Use the one-time verification link sent to your email address.</p>}
          {mode === 'login' && mfaRequired && <label>Authenticator code
            <input inputMode="numeric" pattern="[0-9]{6}" maxLength={6} value={mfaCode}
              onChange={(event) => setMfaCode(event.target.value)} required autoComplete="one-time-code" />
          </label>}
          {error && <p className="form-error">{error}</p>}
          {verificationRequired && mode === 'login' &&
            <button type="button" className="secondary-button" disabled={loading} onClick={() => void resendVerification()}>
              Resend verification email
            </button>}
          <button className="primary-button" type="submit" disabled={loading}>{loading ? 'Please wait...' : mode === 'login' ? 'Sign in' : mode === 'register' ? 'Create workspace' : mode === 'invite' ? 'Accept invitation' : mode === 'forgot' ? 'Send reset link' : mode === 'verify' ? 'Verify email' : 'Reset password'}</button>
          {mode === 'login' && <div className="demo-switch">
              <button type="button" onClick={() => { setEmail('admin@fixpilot.ai'); setPassword('demo123') }}>Operations account</button>
              <button type="button" onClick={() => { setEmail('facilities@harborview.com'); setPassword('demo123') }}>Customer account</button>
            </div>}
          <div className="login-mode-switch">
            {mode !== 'login' && <button type="button" onClick={() => { setMode('login'); setError(''); setNotice(''); setActionLink('') }}>Back to sign in</button>}
            {mode === 'login' && <>
              <button type="button" onClick={() => { setMode('register'); setPassword(''); setError('') }}>Create an organization</button>
              <button type="button" onClick={() => { setMode('invite'); setPassword(''); setError('') }}>Accept a team invitation</button>
              <button type="button" onClick={() => { setMode('forgot'); setPassword(''); setError('') }}>Forgot password?</button>
            </>}
          </div>
        </form>
      </section>
    </main>
  )
}

type PortalRequest = {
  id: string
  reference: string
  title: string
  description: string
  category: string
  requestType?: string
  severity?: string
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  assignedTechnician: string | null
  resolutionSummary: string | null
  responseDueAt?: string | null
  resolutionDueAt?: string | null
}

type PortalSummary = {
  customerName: string
  totalRequests: number
  openRequests: number
  activeRequests: number
  completedRequests: number
}

function CustomerPortal({ user, token, workspaces, onSessionChanged, onLogout }: {
  user: AuthUser
  token: string
  workspaces: AuthWorkspace[]
  onSessionChanged: (session: AuthSession) => void
  onLogout: () => void
}) {
  const [summary, setSummary] = useState<PortalSummary | null>(null)
  const [requests, setRequests] = useState<PortalRequest[]>([])
  const [showCreate, setShowCreate] = useState(false)
  const [selected, setSelected] = useState<PortalRequest | null>(null)
  const [notice, setNotice] = useState('')
  const [workspaceError, setWorkspaceError] = useState('')
  const [showSecurity, setShowSecurity] = useState(false)
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }

  const refresh = useCallback(async () => {
    const requestHeaders = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }
    const [summaryResponse, requestResponse] = await Promise.all([
      fetch(`${apiUrl}/api/customer-portal/summary`, { headers: requestHeaders }),
      fetch(`${apiUrl}/api/customer-portal/requests`, { headers: requestHeaders }),
    ])
    if (summaryResponse.ok) setSummary(await summaryResponse.json())
    if (requestResponse.ok) setRequests(await requestResponse.json())
  }, [token])

  useEffect(() => { void refresh() }, [refresh])

  async function switchWorkspace(organizationId: string) {
    setWorkspaceError('')
    try {
      const response = await fetch(`${apiUrl}/api/auth/switch-workspace`, {
        method: 'POST',
        credentials: 'include',
        headers,
        body: JSON.stringify({ organizationId }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok) {
        setWorkspaceError(result?.message ?? 'Could not switch workspace.')
        return
      }
      onSessionChanged(result as AuthSession)
    } catch (reason) {
      setWorkspaceError(reason instanceof Error ? reason.message : 'Could not switch workspace.')
    }
  }

  async function createRequest(input: { title: string; description: string }) {
    const response = await fetch(`${apiUrl}/api/customer-portal/requests`, {
      method: 'POST',
      headers,
      body: JSON.stringify(input),
    })
    if (!response.ok) throw new Error('Could not submit the service request')
    setShowCreate(false)
    setNotice('Your service request was submitted')
    await refresh()
  }

  return (
    <div className="portal-page">
      <header className="portal-header">
        <div className="brand-lockup"><span className="brand-mark">FP</span><strong>FixPilot</strong></div>
        <div className="portal-account">
          <div><strong>{summary?.customerName ?? user.name}</strong><small>Customer portal</small></div>
          {workspaces.length > 1 && <select aria-label="Switch workspace" value={user.organizationId}
            onChange={(event) => void switchWorkspace(event.target.value)}>
            {workspaces.map((workspace) => <option value={workspace.organizationId} key={workspace.organizationId}>
              {workspace.organizationName} · {workspace.role}
            </option>)}
          </select>}
          {workspaceError && <small className="workspace-error">{workspaceError}</small>}
          <button onClick={() => setShowSecurity(!showSecurity)}>{showSecurity ? 'My requests' : 'Security'}</button>
          <button onClick={onLogout}>Sign out</button>
        </div>
      </header>

      <main className="portal-content">
        {showSecurity ? <AccountSecurity token={token} onLogout={onLogout} /> : <>
        <div className="portal-heading">
          <div><p className="eyebrow">Service desk</p><h1>My requests</h1></div>
          <button className="primary-button" onClick={() => setShowCreate(true)}>+ Submit request</button>
        </div>

        {notice && <div className="notice" onClick={() => setNotice('')}>{notice}<span>×</span></div>}

        {summary && <section className="portal-metrics">
          <article><span>Total requests</span><strong>{summary.totalRequests}</strong></article>
          <article><span>Open</span><strong>{summary.openRequests}</strong></article>
          <article><span>In progress</span><strong>{summary.activeRequests}</strong></article>
          <article><span>Completed</span><strong>{summary.completedRequests}</strong></article>
        </section>}

        <section className="portal-list">
          <div className="portal-list-heading"><h2>Request history</h2><span>{requests.length} records</span></div>
          {requests.length === 0
            ? <div className="empty-state"><strong>No service requests</strong><span>Submit a request to start the process.</span></div>
            : requests.map((request) => (
              <button className="portal-request" key={request.id} onClick={() => setSelected(request)}>
                <div className="portal-request-main">
                  <span className={`request-icon priority-${request.priority.toLowerCase()}`}>{request.category.charAt(0)}</span>
                  <div><strong>{request.title}</strong><small>{request.reference} · {request.category}</small></div>
                </div>
                <div className="portal-request-meta">
                  <span className={`portal-status status-${request.status.toLowerCase()}`}>{formatStatus(request.status)}</span>
                  <small>{new Date(request.createdAt).toLocaleDateString()}</small>
                </div>
              </button>
            ))}
        </section>
        </>}
      </main>

      {showCreate && <PortalCreateDialog onClose={() => setShowCreate(false)} onCreate={createRequest} />}
      {selected && <PortalRequestDialog request={selected} token={token}
        onClose={() => setSelected(null)} onUpdated={refresh} />}
    </div>
  )
}

function TechnicianPortal({ user, token, workspaces, onSessionChanged, onLogout }: {
  user: AuthUser
  token: string
  workspaces: AuthWorkspace[]
  onSessionChanged: (session: AuthSession) => void
  onLogout: () => void
}) {
  const [workOrders, setWorkOrders] = useState<TechnicianWorkOrder[]>([])
  const [selected, setSelected] = useState<TechnicianWorkOrder | null>(null)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(true)
  const [switchingWorkspace, setSwitchingWorkspace] = useState(false)
  const [showSecurity, setShowSecurity] = useState(false)

  const loadWorkOrders = useCallback(async () => {
    const response = await fetch(`${apiUrl}/api/technician-portal/work-orders`, {
      headers: { Authorization: `Bearer ${token}` },
    })
    const result = await response.json().catch(() => null)
    if (!response.ok)
      throw new Error(result?.message ?? 'Could not load assigned work.')
    return result as TechnicianWorkOrder[]
  }, [token])

  useEffect(() => {
    let active = true
    loadWorkOrders()
      .then((items) => { if (active) setWorkOrders(items) })
      .catch((reason: unknown) => {
        if (active)
          setError(reason instanceof Error ? reason.message : 'Could not load assigned work.')
      })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [loadWorkOrders])

  async function refresh() {
    try {
      setWorkOrders(await loadWorkOrders())
      setError('')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load assigned work.')
    }
  }

  async function switchWorkspace(organizationId: string) {
    setSwitchingWorkspace(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/auth/switch-workspace`, {
        method: 'POST',
        credentials: 'include',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ organizationId }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not switch workspace.')
      onSessionChanged(result as AuthSession)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not switch workspace.')
    } finally {
      setSwitchingWorkspace(false)
    }
  }

  return (
    <div className="portal-page">
      <header className="portal-header">
        <div className="brand-lockup"><span className="brand-mark">FP</span><strong>FixPilot</strong></div>
        <div className="portal-account">
          <div><strong>{user.name}</strong><small>Technician workspace</small></div>
          {workspaces.length > 1 && <select aria-label="Switch workspace" value={user.organizationId}
            disabled={switchingWorkspace}
            onChange={(event) => void switchWorkspace(event.target.value)}>
            {workspaces.map((workspace) => <option value={workspace.organizationId} key={workspace.organizationId}>
              {workspace.organizationName} · {workspace.role}
            </option>)}
          </select>}
            <button onClick={() => setShowSecurity(!showSecurity)}>{showSecurity ? 'Assigned work' : 'Security'}</button>
          <button onClick={onLogout}>Sign out</button>
        </div>
      </header>
      <main className="portal-content">
        {showSecurity ? <AccountSecurity token={token} onLogout={onLogout} /> : <>
        <div className="portal-heading">
          <div><p className="eyebrow">{user.organizationName}</p><h1>Assigned work</h1></div>
          <button className="secondary-button" onClick={() => void refresh()}>Refresh</button>
        </div>
        {error && <p className="form-error">{error}</p>}
        {loading ? <div className="empty-state"><span>Loading assigned work...</span></div>
          : workOrders.length === 0
            ? <div className="empty-state"><strong>No assigned work</strong><span>New assignments will appear here.</span></div>
            : <section className="work-order-list">
              {workOrders.map((workOrder) => (
                <button className="work-order-card" key={workOrder.id} onClick={() => setSelected(workOrder)}>
                  <div className="work-order-top">
                    <span className={`badge priority-${workOrder.priority.toLowerCase()}`}>{workOrder.priority}</span>
                    <span className={`portal-status status-${workOrder.status.toLowerCase()}`}>{formatStatus(workOrder.status)}</span>
                  </div>
                  <h2>{workOrder.title}</h2>
                  <p>{workOrder.reference} · {workOrder.category}</p>
                  <p>{workOrder.customer ?? 'Customer'} · Updated {new Date(workOrder.updatedAt).toLocaleString()}</p>
                  <span className="work-order-open">Open work order →</span>
                </button>
              ))}
            </section>}
        </>}
      </main>
      {selected && <TechnicianWorkOrderDialog
        workOrder={selected}
        token={token}
        onClose={() => setSelected(null)}
        onUpdated={refresh}
      />}
    </div>
  )
}

function TechnicianWorkOrderDialog({ workOrder, token, onClose, onUpdated }: {
  workOrder: TechnicianWorkOrder
  token: string
  onClose: () => void
  onUpdated: () => Promise<void>
}) {
  const [activities, setActivities] = useState<RequestActivity[]>([])
  const [status, setStatus] = useState(workOrder.status === 'Assigned' ? 'InProgress' : workOrder.status)
  const [note, setNote] = useState('')
  const [minutesWorked, setMinutesWorked] = useState('')
  const [customerVisible, setCustomerVisible] = useState(false)
  const [summary, setSummary] = useState(workOrder.resolutionSummary ?? '')
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let active = true
    fetch(`${apiUrl}/api/technician-portal/work-orders/${workOrder.id}/activity`, {
      headers: { Authorization: `Bearer ${token}` },
    })
      .then(async (response) => {
        if (!response.ok)
          throw new Error('Could not load work history.')
        return response.json() as Promise<RequestActivity[]>
      })
      .then((items) => { if (active) setActivities(items) })
      .catch((reason: unknown) => {
        if (active)
          setError(reason instanceof Error ? reason.message : 'Could not load work history.')
      })
    return () => { active = false }
  }, [token, workOrder.id])

  async function submitUpdate(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/technician-portal/work-orders/${workOrder.id}/updates`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({
          status,
          note,
          minutesWorked: minutesWorked ? Number(minutesWorked) : null,
          customerVisible,
        }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not save work update.')
      await onUpdated()
      onClose()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not save work update.')
    } finally {
      setSaving(false)
    }
  }

  async function submitCompletion(event: FormEvent) {
    event.preventDefault()
    setSaving(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/technician-portal/work-orders/${workOrder.id}/completion`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({
          customerSummary: summary,
          minutesWorked: minutesWorked ? Number(minutesWorked) : null,
        }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not submit work for review.')
      await onUpdated()
      onClose()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not submit work for review.')
    } finally {
      setSaving(false)
    }
  }

  const canUpdate = workOrder.status === 'Assigned' ||
    workOrder.status === 'InProgress' || workOrder.status === 'OnHold'

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <article className="dialog work-order-dialog" onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading">
          <div><p className="eyebrow">{workOrder.reference}</p><h3>{workOrder.title}</h3></div>
          <button type="button" onClick={onClose}>×</button>
        </div>
        <dl className="detail-grid">
          <div><dt>Customer</dt><dd>{workOrder.customer ?? '—'}</dd></div>
          <div><dt>Status</dt><dd>{formatStatus(workOrder.status)}</dd></div>
          <div><dt>Priority</dt><dd>{workOrder.priority}</dd></div>
          <div><dt>Category</dt><dd>{workOrder.category}</dd></div>
        </dl>
        <div className="detail-description"><dt>Issue</dt><dd>{workOrder.description}</dd></div>
        <ActivityTimeline activities={activities} />
        {canUpdate && <form className="workflow-form" onSubmit={submitUpdate}>
          <h4>Record work update</h4>
          <label>Status
            <select value={status} onChange={(event) => setStatus(event.target.value)}>
              {['InProgress', 'OnHold'].map((value) => <option key={value} value={value}>{formatStatus(value)}</option>)}
            </select>
          </label>
          <label>Work notes<textarea value={note} onChange={(event) => setNote(event.target.value)} required minLength={2} maxLength={2000} /></label>
          <label>Minutes worked<input type="number" min="0" max="1440" value={minutesWorked} onChange={(event) => setMinutesWorked(event.target.value)} /></label>
          <label className="checkbox-label"><input type="checkbox" checked={customerVisible} onChange={(event) => setCustomerVisible(event.target.checked)} /> Share this update with the customer</label>
          <button className="primary-button" disabled={saving}>{saving ? 'Saving...' : 'Save update'}</button>
        </form>}
        {workOrder.status === 'InProgress' && <form className="workflow-form" onSubmit={submitCompletion}>
          <h4>Submit work for review</h4>
          <label>Customer-facing completion summary
            <textarea value={summary} onChange={(event) => setSummary(event.target.value)} required minLength={2} maxLength={2000} />
          </label>
          <button className="primary-button" disabled={saving}>{saving ? 'Submitting...' : 'Submit for review'}</button>
        </form>}
        {workOrder.status === 'CompletionSubmitted' && <p className="review-pending">Your completion is waiting for manager review.</p>}
        {workOrder.status === 'Completed' && workOrder.resolutionSummary &&
          <div className="detail-description"><dt>Approved resolution</dt><dd>{workOrder.resolutionSummary}</dd></div>}
        {error && <p className="form-error">{error}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onClose}>Close</button></div>
      </article>
    </div>
  )
}

function formatStatus(status: string) {
  if (status === 'InProgress') return 'In progress'
  if (status === 'OnHold') return 'On hold'
  if (status === 'CompletionSubmitted') return 'Awaiting review'
  return status
}

function ActivityTimeline({ activities, showVisibility = false }: {
  activities: RequestActivity[]
  showVisibility?: boolean
}) {
  return (
    <section className="activity-timeline">
      <h4>Activity</h4>
      {activities.length === 0
        ? <p>No activity recorded yet.</p>
        : activities.map((activity) => (
          <article className="activity-entry" key={activity.id}>
            <div className="activity-entry-heading">
              <strong>{activity.actorName}</strong>
              <time dateTime={activity.createdAt}>{new Date(activity.createdAt).toLocaleString()}</time>
            </div>
            <p>{activity.message}</p>
            {activity.minutesWorked !== null && <small>{activity.minutesWorked} minutes logged</small>}
            {showVisibility && <span className={`activity-visibility ${activity.isCustomerVisible ? 'public' : ''}`}>
              {activity.isCustomerVisible ? 'Customer visible' : 'Internal'}
            </span>}
          </article>
        ))}
    </section>
  )
}

function PortalCreateDialog({ onClose, onCreate }: {
  onClose: () => void
  onCreate: (input: { title: string; description: string }) => Promise<void>
}) {
  const [title, setTitle] = useState('')
  const [description, setDescription] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState('')

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSubmitting(true)
    setError('')
    try { await onCreate({ title, description }) }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Could not submit request') }
    finally { setSubmitting(false) }
  }

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <form className="dialog" onSubmit={submit} onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading"><div><p className="eyebrow">Customer service desk</p><h3>Submit a service request</h3></div><button type="button" onClick={onClose}>×</button></div>
        <label>Issue title<input value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Printer not connecting" required /></label>
        <label>Description<textarea value={description} onChange={(event) => setDescription(event.target.value)} placeholder="Describe the issue and how it affects your team..." required /></label>
        {error && <p className="form-error">{error}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onClose}>Cancel</button><button type="submit" className="primary-button" disabled={submitting}>{submitting ? 'Submitting...' : 'Submit request'}</button></div>
      </form>
    </div>
  )
}

function PortalRequestDialog({ request, token, onClose, onUpdated }: {
  request: PortalRequest
  token: string
  onClose: () => void
  onUpdated: () => Promise<void>
}) {
  const [activities, setActivities] = useState<RequestActivity[]>([])
  const [comments, setComments] = useState<RequestComment[]>([])
  const [attachments, setAttachments] = useState<RequestAttachment[]>([])
  const [commentBody, setCommentBody] = useState('')
  const [cancelReason, setCancelReason] = useState('')
  const [activityError, setActivityError] = useState('')

  useEffect(() => {
    let active = true
    const base = `${apiUrl}/api/customer-portal/requests/${request.id}`
    Promise.all([
      fetch(`${base}/activity`, { headers: { Authorization: `Bearer ${token}` } }),
      fetch(`${base}/comments`, { headers: { Authorization: `Bearer ${token}` } }),
      fetch(`${base}/attachments`, { headers: { Authorization: `Bearer ${token}` } }),
    ]).then(async (responses) => {
      const failed = responses.find((response) => !response.ok)
      if (failed)
        throw new Error(`Could not load request updates (${failed.status}).`)
      return Promise.all(responses.map((response) => response.json()))
    }).then(([nextActivities, nextComments, nextAttachments]) => {
      if (!active) return
      setActivities(nextActivities as RequestActivity[])
      setComments(nextComments as RequestComment[])
      setAttachments(nextAttachments as RequestAttachment[])
    }).catch((reason: unknown) => {
      if (active)
        setActivityError(reason instanceof Error ? reason.message : 'Could not load request updates.')
    })
    return () => { active = false }
  }, [request.id, token])

  async function addCustomerComment(event: FormEvent) {
    event.preventDefault()
    setActivityError('')
    try {
      const response = await fetch(`${apiUrl}/api/customer-portal/requests/${request.id}/comments`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ body: commentBody }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not add your comment.')
      setCommentBody('')
      setComments((current) => [...current, result as RequestComment])
      await onUpdated()
    } catch (reason) {
      setActivityError(reason instanceof Error ? reason.message : 'Could not add your comment.')
    }
  }

  async function uploadCustomerAttachment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const file = (form.elements.namedItem('attachment') as HTMLInputElement).files?.[0]
    if (!file) return
    setActivityError('')
    try {
      const data = new FormData()
      data.append('file', file)
      const response = await fetch(`${apiUrl}/api/customer-portal/requests/${request.id}/attachments`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}` },
        body: data,
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not upload this attachment.')
      form.reset()
      setAttachments((current) => [...current, result as RequestAttachment])
    } catch (reason) {
      setActivityError(reason instanceof Error ? reason.message : 'Could not upload this attachment.')
    }
  }

  async function cancelCustomerRequest() {
    setActivityError('')
    try {
      const response = await fetch(`${apiUrl}/api/customer-portal/requests/${request.id}/cancel`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ reason: cancelReason }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not cancel this request.')
      await onUpdated()
      onClose()
    } catch (reason) {
      setActivityError(reason instanceof Error ? reason.message : 'Could not cancel this request.')
    }
  }

  async function downloadCustomerAttachment(attachment: RequestAttachment) {
    setActivityError('')
    try {
      const response = await fetch(
        `${apiUrl}/api/customer-portal/requests/${request.id}/attachments/${attachment.id}`,
        { headers: { Authorization: `Bearer ${token}` } })
      if (!response.ok)
        throw new Error(`Could not download attachment (${response.status}).`)
      const url = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = url
      link.download = attachment.fileName
      document.body.append(link)
      link.click()
      link.remove()
      window.setTimeout(() => URL.revokeObjectURL(url), 1000)
    } catch (reason) {
      setActivityError(reason instanceof Error ? reason.message : 'Could not download attachment.')
    }
  }

  const visibleStep = request.status === 'Completed' ? 4
    : request.status === 'CompletionSubmitted' ? 3
    : request.status === 'InProgress' || request.status === 'OnHold' ? 3
    : request.status === 'Assigned' ? 2
    : request.status === 'Triaged' ? 1
    : 0

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <article className="dialog portal-detail" onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading"><div><p className="eyebrow">{request.reference}</p><h3>{request.title}</h3></div><button type="button" onClick={onClose}>×</button></div>
        <div className="detail-status">
          {['Submitted', 'Triaged', 'Assigned', 'Working', 'Completed'].map((label, index) => (
            <div className={index <= visibleStep ? 'complete' : ''} key={label}><span>{index + 1}</span><small>{label}</small></div>
          ))}
        </div>
        <dl className="detail-grid">
          <div><dt>Category</dt><dd>{request.category}</dd></div>
          <div><dt>Type</dt><dd>{request.requestType ?? 'Incident'}</dd></div>
          <div><dt>Priority</dt><dd>{request.priority}</dd></div>
          <div><dt>Severity</dt><dd>{request.severity ?? '—'}</dd></div>
          <div><dt>Status</dt><dd>{formatStatus(request.status)}</dd></div>
          <div><dt>Technician</dt><dd>{request.assignedTechnician ?? 'Awaiting assignment'}</dd></div>
          <div><dt>Response due</dt><dd>{request.responseDueAt ? new Date(request.responseDueAt).toLocaleString() : '—'}</dd></div>
          <div><dt>Resolution due</dt><dd>{request.resolutionDueAt ? new Date(request.resolutionDueAt).toLocaleString() : '—'}</dd></div>
        </dl>
        <div className="detail-description"><dt>Description</dt><dd>{request.description}</dd></div>
        {request.resolutionSummary && <div className="detail-description"><dt>Resolution</dt><dd>{request.resolutionSummary}</dd></div>}
        <section className="workflow-form request-collaboration">
          <h4>Conversation</h4>
          <div className="request-comments">{comments.map((comment) => <article key={comment.id}>
            <div><strong>{comment.authorName}</strong><small>{new Date(comment.createdAt).toLocaleString()}</small></div>
            <p>{comment.body}</p>
          </article>)}
            {comments.length === 0 && <p>No comments yet.</p>}
          </div>
          {request.status !== 'Cancelled' && <form onSubmit={(event) => void addCustomerComment(event)}>
            <label>Add a comment<textarea value={commentBody} onChange={(event) => setCommentBody(event.target.value)} required minLength={1} maxLength={4000} /></label>
            <button className="primary-button">Send comment</button>
          </form>}
        </section>
        <section className="workflow-form request-collaboration">
          <h4>Attachments</h4>
          <p>Maximum size 8 MB. Uploads require malware scanning by the service provider.</p>
          {request.status !== 'Cancelled' && <form onSubmit={(event) => void uploadCustomerAttachment(event)}>
            <label>Choose a file<input name="attachment" type="file" required /></label>
            <button className="secondary-button">Upload attachment</button>
          </form>}
          {attachments.map((attachment) => <article className="request-suggestion" key={attachment.id}>
            <div><strong>{attachment.fileName}</strong><small>{(attachment.sizeBytes / 1024).toFixed(1)} KB</small></div>
            <button className="secondary-button" type="button" onClick={() => void downloadCustomerAttachment(attachment)}>Download</button>
          </article>)}
        </section>
        {(request.status === 'New' || request.status === 'Triaged') && <section className="workflow-form request-collaboration">
          <h4>Cancel request</h4>
          <label>Reason<textarea value={cancelReason} onChange={(event) => setCancelReason(event.target.value)} required minLength={2} maxLength={1000} /></label>
          <button className="danger-button" type="button" disabled={cancelReason.trim().length < 2}
            onClick={() => void cancelCustomerRequest()}>Cancel this request</button>
        </section>}
        <ActivityTimeline activities={activities} />
        {activityError && <p className="form-error">{activityError}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={() => window.print()}>Print report</button><button type="button" className="primary-button" onClick={onClose}>Done</button></div>
      </article>
    </div>
  )
}

function Workspace({ user, token, workspaces, onSessionChanged, onOrganizationChanged, onLogout }: {
  user: AuthUser
  token: string
  workspaces: AuthWorkspace[]
  onSessionChanged: (session: AuthSession) => void
  onOrganizationChanged: (profile: { id: string; name: string; slug: string }) => void
  onLogout: () => void
}) {
  const [page, setPage] = useState('Overview')
  const [dashboard, setDashboard] = useState<Dashboard | null>(null)
  const [requests, setRequests] = useState<ServiceRequest[]>([])
  const [customers, setCustomers] = useState<Customer[]>([])
  const [technicians, setTechnicians] = useState<Technician[]>([])
  const [selectedRequest, setSelectedRequest] = useState<ServiceRequest | null>(null)
  const [showCreate, setShowCreate] = useState(false)
  const [notice, setNotice] = useState('')
  const [workspaceError, setWorkspaceError] = useState('')
  const [switchingWorkspace, setSwitchingWorkspace] = useState(false)
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }

  const refresh = useCallback(async () => {
    const requestHeaders = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }
    try {
      const [dashboardResponse, requestResponse, customerResponse, technicianResponse] = await Promise.all([
        fetch(`${apiUrl}/api/dashboard`, { headers: requestHeaders }),
        fetch(`${apiUrl}/api/requests`, { headers: requestHeaders }),
        fetch(`${apiUrl}/api/customers`, { headers: requestHeaders }),
        fetch(`${apiUrl}/api/technicians`, { headers: requestHeaders }),
      ])
      const failedResponse = [dashboardResponse, requestResponse, customerResponse, technicianResponse]
        .find((response) => !response.ok)
      if (failedResponse)
        throw new Error(`Could not load workspace modules (HTTP ${failedResponse.status}).`)
      setDashboard(await dashboardResponse.json())
      setRequests(await requestResponse.json())
      const customerPage = await customerResponse.json() as CustomerPage
      setCustomers(customerPage.items)
      setTechnicians(await technicianResponse.json())
      setWorkspaceError('')
    } catch (reason) {
      setWorkspaceError(reason instanceof TypeError
        ? 'Cannot reach the FixPilot API. Start the app services with "docker compose up --build".'
        : reason instanceof Error ? reason.message : 'Could not load workspace modules.')
    }
  }, [token])

  useEffect(() => { void refresh() }, [refresh])

  async function switchWorkspace(organizationId: string) {
    setSwitchingWorkspace(true)
    setWorkspaceError('')
    try {
      const response = await fetch(`${apiUrl}/api/auth/switch-workspace`, {
        method: 'POST',
        credentials: 'include',
        headers,
        body: JSON.stringify({ organizationId }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not switch workspace.')
      onSessionChanged(result as AuthSession)
    } catch (reason) {
      setWorkspaceError(reason instanceof Error ? reason.message : 'Could not switch workspace.')
    } finally {
      setSwitchingWorkspace(false)
    }
  }

  async function createRequest(input: {
    customerId: string
    title: string
    description: string
    requestType: string
    source: string
  }) {
    const response = await fetch(`${apiUrl}/api/requests`, {
      method: 'POST', headers,
      body: JSON.stringify({
        customerId: input.customerId,
        title: input.title,
        description: input.description,
        requestType: input.requestType,
        source: input.source,
      }),
    })
    if (!response.ok) throw new Error('Could not create the request')
    setShowCreate(false)
    setNotice('Request created and rule-based triage completed')
    await refresh()
  }

  async function assignRequest(requestId: string, technicianId: string) {
    const response = await fetch(`${apiUrl}/api/requests/${requestId}/assign`, {
      method: 'PATCH', headers, body: JSON.stringify({ technicianId }),
    })
    if (!response.ok) {
      const result = await response.json().catch(() => null)
      throw new Error(result?.message ?? 'Could not assign technician.')
    }
    setNotice('Technician assigned')
    await refresh()
  }

  async function updateStatus(requestId: string, status: string) {
    const response = await fetch(`${apiUrl}/api/requests/${requestId}/status`, {
      method: 'PATCH', headers, body: JSON.stringify({ status }),
    })
    if (!response.ok) {
      const result = await response.json().catch(() => null)
      throw new Error(result?.message ?? 'Could not update request status.')
    }
    setNotice(`Request moved to ${status}`)
    await refresh()
  }

  return (
    <div className="workspace">
      <aside className="sidebar">
        <div className="brand-lockup"><span className="brand-mark">FP</span><strong>FixPilot AI</strong></div>
        {workspaces.length > 1 && <label className="workspace-picker">Workspace
          <select value={user.organizationId} disabled={switchingWorkspace} onChange={(event) => void switchWorkspace(event.target.value)}>
            {workspaces.map((workspace) => <option value={workspace.organizationId} key={workspace.organizationId}>
              {workspace.organizationName} · {workspace.role}
            </option>)}
          </select>
        </label>}
        {workspaceError && <p className="workspace-error" role="alert">{workspaceError}</p>}
        <nav aria-label="Workspace">
          {['Overview', 'Service Requests', 'Customers', 'Technicians', 'Analytics', 'Security', ...(user.role === 'Admin' || user.role === 'Owner' ? ['Organization'] : [])].map((item) =>
            <button type="button" className={page === item ? 'active' : ''} aria-pressed={page === item} key={item} onClick={() => setPage(item)}>
              <span aria-hidden="true">{item === 'Overview' ? 'OV' : item === 'Service Requests' ? 'SR' : item === 'Customers' ? 'CU' : item === 'Organization' ? 'OR' : item === 'Security' ? 'SE' : item === 'Analytics' ? 'AN' : 'TE'}</span>{item}
            </button>
          )}
        </nav>
        <div className="sidebar-footer">
          <div className="avatar">{user.name.split(' ').map((part) => part[0]).join('')}</div>
          <div><strong>{user.name}</strong><small>{user.role}</small></div>
          <button title="Sign out" onClick={onLogout}>↪</button>
        </div>
      </aside>

      <main className="content">
        <header className="content-header">
          <div><p>{user.organizationName}</p><h2>{page}</h2></div>
          {page !== 'Technicians' && page !== 'Customers' && page !== 'Organization' && page !== 'Security' && page !== 'Analytics' &&
            <button className="primary-button" onClick={() => setShowCreate(true)}>+ New request</button>}
        </header>
        {notice && <div className="notice" onClick={() => setNotice('')}>{notice}<span>×</span></div>}

        {page === 'Overview' && <Overview dashboard={dashboard} requests={requests} />}
        {page === 'Service Requests' && <RequestTable
          requests={requests}
          technicians={technicians}
          onAssign={(requestId, technicianId) => void assignRequest(requestId, technicianId)
            .catch((reason: unknown) => setWorkspaceError(reason instanceof Error ? reason.message : 'Could not assign technician.'))}
          onStatus={(requestId, status) => void updateStatus(requestId, status)
            .catch((reason: unknown) => setWorkspaceError(reason instanceof Error ? reason.message : 'Could not update request status.'))}
          onSelect={setSelectedRequest}
        />}
        {page === 'Customers' && <CustomerCrm token={token} onChanged={refresh} />}
        {page === 'Technicians' && <TechnicianTable technicians={technicians} />}
        {page === 'Analytics' && <AccountServiceInsights token={token} />}
        {page === 'Security' && <AccountSecurity token={token} onLogout={onLogout} />}
        {page === 'Organization' && <OrganizationAdmin key={user.organizationId} token={token} onProfileChanged={onOrganizationChanged} />}
      </main>

      {showCreate && <CreateRequestDialog customers={customers} onClose={() => setShowCreate(false)} onCreate={createRequest} />}
      {selectedRequest && <RequestReviewDialog
        request={selectedRequest}
        token={token}
        onClose={() => setSelectedRequest(null)}
        onUpdated={async () => {
          setSelectedRequest(null)
          await refresh()
        }}
      />}
    </div>
  )
}

function Overview({ dashboard, requests }: { dashboard: Dashboard | null; requests: ServiceRequest[] }) {
  const cards = dashboard ? [
    ['Total requests', dashboard.totalRequests, 'All work'],
    ['Open', dashboard.openRequests, 'Needs triage'],
    ['Active', dashboard.activeRequests, 'In progress'],
    ['Critical', dashboard.criticalRequests, 'Immediate action'],
  ] : []

  return (
    <div className="overview">
      <section className="metric-grid">
        {cards.map(([label, value, detail]) => (
          <article className="metric-card" key={String(label)}>
            <span>{String(label)}</span><strong>{String(value)}</strong><small>{String(detail)}</small>
          </article>
        ))}
      </section>
      <section className="panel">
        <div className="panel-heading"><div><p className="eyebrow">Live operations</p><h3>Recent service requests</h3></div></div>
        <RequestTable requests={requests.slice(0, 6)} technicians={[]} compact />
      </section>
      {dashboard && <section className="summary-grid">
        <article className="panel"><p className="eyebrow">Technician capacity</p><strong className="large-number">{dashboard.availableTechnicians}</strong><span>available technicians</span></article>
        <article className="panel"><p className="eyebrow">Customer base</p><strong className="large-number">{dashboard.customerCount}</strong><span>active customers</span></article>
        <article className="panel"><p className="eyebrow">Completion</p><strong className="large-number">{dashboard.completedRequests}</strong><span>completed requests</span></article>
      </section>}
    </div>
  )
}

function RequestTable({ requests, technicians, onAssign, onStatus, onSelect, compact = false }: {
  requests: ServiceRequest[]
  technicians: Technician[]
  onAssign?: (requestId: string, technicianId: string) => void
  onStatus?: (requestId: string, status: string) => void
  onSelect?: (request: ServiceRequest) => void
  compact?: boolean
}) {
  if (!requests.length) return <div className="empty-state"><strong>No service requests yet</strong><span>Create the first one to start the workflow.</span></div>
  return (
    <div className="table-wrap">
      <table>
        <thead><tr><th>Request</th><th>Customer</th><th>Priority</th><th>Status</th>{!compact && <th>Technician</th>}</tr></thead>
        <tbody>{requests.map((request) => (
          <tr key={request.id}>
            <td>
              {onSelect
                ? <button className="request-open-button" onClick={() => onSelect(request)}>{request.title}</button>
                : <strong>{request.title}</strong>}
              <small>{request.reference} · {request.category}</small>
            </td>
            <td>{request.customer?.name ?? '—'}</td>
            <td><span className={`badge priority-${request.priority.toLowerCase()}`}>{request.priority}</span></td>
            <td>
              <span className="status-text">{formatStatus(request.status)}</span>
              {request.status === 'CompletionSubmitted' && onSelect &&
                <button className="review-button" onClick={() => onSelect(request)}>Review work</button>}
              {onStatus && managerStatusChoices(request.status).length > 0 &&
                <select className="inline-select" value={request.status}
                  aria-label={`Update status for ${request.reference}`}
                  onChange={(event) => onStatus(request.id, event.target.value)}>
                  {[request.status, ...managerStatusChoices(request.status)].map((status) =>
                    <option key={status} value={status}>{formatStatus(status)}</option>)}
                </select>}
            </td>
            {!compact && <td>{onAssign
              && ['New', 'Triaged', 'Assigned'].includes(request.status)
              ? <select className="inline-select" value={request.assignedTechnician?.id ?? ''} onChange={(event) => event.target.value && onAssign(request.id, event.target.value)}>
                  <option value="">Assign technician</option>
                  {technicians.map((technician) => <option value={technician.id} key={technician.id}>{technician.name}</option>)}
                </select>
              : request.assignedTechnician?.name ?? 'Unassigned'}</td>}
          </tr>
        ))}</tbody>
      </table>
    </div>
  )
}

function managerStatusChoices(status: string) {
  if (status === 'New')
    return ['Triaged', 'Cancelled']
  if (['Triaged', 'Assigned', 'InProgress', 'OnHold', 'CompletionSubmitted'].includes(status))
    return ['Cancelled']
  return []
}

function RequestReviewDialog({ request, token, onClose, onUpdated }: {
  request: ServiceRequest
  token: string
  onClose: () => void
  onUpdated: () => Promise<void>
}) {
  const [activities, setActivities] = useState<RequestActivity[]>([])
  const [comments, setComments] = useState<RequestComment[]>([])
  const [attachments, setAttachments] = useState<RequestAttachment[]>([])
  const [duplicates, setDuplicates] = useState<DuplicateSuggestion[]>([])
  const [assignments, setAssignments] = useState<AssignmentSuggestion[]>([])
  const [slaEvents, setSlaEvents] = useState<SlaEvent[]>([])
  const [customerSummary, setCustomerSummary] = useState(request.resolutionSummary ?? '')
  const [reworkReason, setReworkReason] = useState('')
  const [commentBody, setCommentBody] = useState('')
  const [customerVisible, setCustomerVisible] = useState(false)
  const [reason, setReason] = useState('')
  const [priority, setPriority] = useState(request.priority)
  const [severity, setSeverity] = useState(request.severity ?? 'Moderate')
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)

  const loadDetails = useCallback(async () => {
    const paths = [
      `/api/requests/${request.id}/activity`,
      `/api/requests/${request.id}/comments`,
      `/api/requests/${request.id}/attachments`,
      `/api/requests/${request.id}/duplicates`,
      `/api/requests/${request.id}/assignment-suggestions`,
      `/api/requests/${request.id}/sla-events`,
    ]
    const responses = await Promise.all(paths.map((path) => fetch(`${apiUrl}${path}`, {
      headers: { Authorization: `Bearer ${token}` },
    })))
    const failed = responses.find((response) => !response.ok)
    if (failed) {
      const body = await failed.json().catch(() => null)
      throw new Error(body?.message ?? `Could not load request details (${failed.status}).`)
    }
    const [nextActivities, nextComments, nextAttachments, nextDuplicates, nextAssignments, nextSlaEvents] =
      await Promise.all(responses.map((response) => response.json()))
    setActivities(nextActivities as RequestActivity[])
    setComments(nextComments as RequestComment[])
    setAttachments(nextAttachments as RequestAttachment[])
    setDuplicates(nextDuplicates as DuplicateSuggestion[])
    setAssignments(nextAssignments as AssignmentSuggestion[])
    setSlaEvents(nextSlaEvents as SlaEvent[])
  }, [request.id, token])

  useEffect(() => {
    let active = true
    loadDetails().catch((reason: unknown) => {
      if (active)
        setError(reason instanceof Error ? reason.message : 'Could not load request details.')
    })
    return () => { active = false }
  }, [loadDetails])

  async function sendManagementRequest(
    path: string,
    method: string,
    body?: object,
    closeAfter = false,
  ): Promise<boolean> {
    setSaving(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/requests/${request.id}/${path}`, {
        method,
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        ...(body ? { body: JSON.stringify(body) } : {}),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not update this request.')
      if (closeAfter)
        await onUpdated()
      else
        await loadDetails()
      return true
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update this request.')
      return false
    } finally {
      setSaving(false)
    }
  }

  async function addComment(event: FormEvent) {
    event.preventDefault()
    const added = await sendManagementRequest('comments', 'POST', {
      body: commentBody,
      customerVisible,
    })
    if (added)
      setCommentBody('')
  }

  async function uploadAttachment(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const form = event.currentTarget
    const file = (form.elements.namedItem('attachment') as HTMLInputElement).files?.[0]
    if (!file)
      return
    setSaving(true)
    setError('')
    try {
      const data = new FormData()
      data.append('file', file)
      const response = await fetch(`${apiUrl}/api/requests/${request.id}/attachments`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${token}` },
        body: data,
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not upload this attachment.')
      form.reset()
      await loadDetails()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not upload this attachment.')
    } finally {
      setSaving(false)
    }
  }

  async function downloadAttachment(attachment: RequestAttachment) {
    setError('')
    try {
      const response = await fetch(
        `${apiUrl}/api/requests/${request.id}/attachments/${attachment.id}`,
        { headers: { Authorization: `Bearer ${token}` } })
      if (!response.ok)
        throw new Error(`Could not download attachment (${response.status}).`)
      const objectUrl = URL.createObjectURL(await response.blob())
      const link = document.createElement('a')
      link.href = objectUrl
      link.download = attachment.fileName
      document.body.append(link)
      link.click()
      link.remove()
      window.setTimeout(() => URL.revokeObjectURL(objectUrl), 1000)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not download attachment.')
    }
  }

  async function deleteAttachment(attachment: RequestAttachment) {
    setSaving(true)
    setError('')
    try {
      const response = await fetch(
        `${apiUrl}/api/requests/${request.id}/attachments/${attachment.id}`,
        { method: 'DELETE', headers: { Authorization: `Bearer ${token}` } })
      if (!response.ok)
        throw new Error(`Could not delete attachment (${response.status}).`)
      await loadDetails()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not delete attachment.')
    } finally {
      setSaving(false)
    }
  }

  async function assignSuggestion(technicianId: string) {
    setSaving(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/requests/${request.id}/assign`, {
        method: 'PATCH',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify({ technicianId }),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not assign this technician.')
      await onUpdated()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not assign this technician.')
    } finally {
      setSaving(false)
    }
  }

  async function review(path: string, body: object) {
    setSaving(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/requests/${request.id}/${path}`, {
        method: path === 'close' ? 'PATCH' : 'POST',
        headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? 'Could not update this request.')
      await onUpdated()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update this request.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <article className="dialog request-review-dialog" onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading">
          <div><p className="eyebrow">{request.reference} · {formatStatus(request.status)}</p><h3>{request.title}</h3></div>
          <button type="button" onClick={onClose}>×</button>
        </div>
        <dl className="detail-grid">
          <div><dt>Customer</dt><dd>{request.customer?.name ?? '—'}</dd></div>
          <div><dt>Technician</dt><dd>{request.assignedTechnician?.name ?? 'Unassigned'}</dd></div>
          <div><dt>Priority</dt><dd>{request.priority} · {request.severity ?? 'Moderate'}</dd></div>
          <div><dt>Category</dt><dd>{request.category}</dd></div>
          <div><dt>Request type</dt><dd>{request.requestType ?? 'Incident'}</dd></div>
          <div><dt>Source</dt><dd>{request.source ?? 'Employee'}</dd></div>
        </dl>
        <div className="detail-description"><dt>Issue</dt><dd>{request.description}</dd></div>
        <div className="module4-grid">
          <section className="workflow-form">
            <h4>Service levels</h4>
            <p>Response due: {request.responseDueAt ? new Date(request.responseDueAt).toLocaleString() : 'Not set'}</p>
            <p>Resolution due: {request.resolutionDueAt ? new Date(request.resolutionDueAt).toLocaleString() : 'Not set'}</p>
            <p>Escalation level: {request.escalationLevel ?? 0}</p>
            {request.slaPausedAt
              ? <><p>Paused: {request.slaPauseReason}</p>
                <button className="secondary-button" disabled={saving}
                  onClick={() => void sendManagementRequest('sla/resume', 'POST', undefined, true)}>Resume SLA</button></>
              : <><label>Pause reason<textarea value={reason} onChange={(event) => setReason(event.target.value)} maxLength={1000} /></label>
                <button className="secondary-button" disabled={saving || reason.trim().length < 2}
                  onClick={() => void sendManagementRequest('sla/pause', 'POST', { reason }, true)}>Pause SLA</button></>}
            <h4>Adjust request priority</h4>
            <label>Priority<select value={priority} onChange={(event) => setPriority(event.target.value)}>
              {['Low', 'Medium', 'High', 'Critical'].map((item) => <option key={item}>{item}</option>)}
            </select></label>
            <label>Severity<select value={severity} onChange={(event) => setSeverity(event.target.value)}>
              {['Low', 'Moderate', 'High', 'Critical'].map((item) => <option key={item}>{item}</option>)}
            </select></label>
            <label>Change reason<input value={reason} onChange={(event) => setReason(event.target.value)} maxLength={1000} /></label>
            <div className="dialog-actions">
              <button className="secondary-button" disabled={saving || reason.trim().length < 2}
                onClick={() => void sendManagementRequest('priority', 'PATCH', { priority, reason }, true)}>Save priority</button>
              <button className="secondary-button" disabled={saving || reason.trim().length < 2}
                onClick={() => void sendManagementRequest('severity', 'PATCH', { severity, reason }, true)}>Save severity</button>
            </div>
            {request.status === 'Completed' && <button className="secondary-button" disabled={saving}
              onClick={() => void sendManagementRequest('reopen', 'POST', { reason }, true)}>Reopen request</button>}
            {!['Completed', 'Cancelled'].includes(request.status) &&
              <button className="danger-button" disabled={saving || reason.trim().length < 2}
                onClick={() => void sendManagementRequest('cancel', 'POST', { reason }, true)}>Cancel request</button>}
          </section>

          <section className="workflow-form">
            <h4>Duplicate requests</h4>
            {request.duplicateOfRequestId
              ? <p>This request is linked to another request.
                <button className="secondary-button" disabled={saving}
                  onClick={() => void sendManagementRequest('duplicate-link', 'DELETE', undefined, true)}>Remove link</button>
              </p>
              : <div className="request-suggestions">{duplicates.map((duplicate) => <article key={duplicate.id}>
                <div><strong>{duplicate.reference} · {duplicate.title}</strong>
                  <small>{duplicate.category} · {(duplicate.similarity * 100).toFixed(0)}% match · {duplicate.status}</small></div>
                <button className="secondary-button" disabled={saving} onClick={() =>
                  void sendManagementRequest('duplicate-link', 'POST',
                    { duplicateOfRequestId: duplicate.id }, true)}>Link</button>
              </article>)}
                {duplicates.length === 0 && <p>No likely duplicates found.</p>}
              </div>}
            <h4>Assignment suggestions</h4>
            <div className="request-suggestions">{assignments.map((suggestion) => <article key={suggestion.technicianId}>
              <div><strong>{suggestion.technicianName}</strong>
                <small>{suggestion.isAvailable ? 'Available' : 'Busy'} · {suggestion.skillMatchCount} skill matches · {suggestion.openWorkOrderCount} open</small></div>
              <button className="secondary-button" disabled={saving || !suggestion.isAvailable}
                onClick={() => void assignSuggestion(suggestion.technicianId)}>Assign</button>
            </article>)}</div>
          </section>
        </div>

        <section className="workflow-form request-collaboration">
          <div><h4>Request comments</h4><p>Internal notes are hidden from the customer; mark a reply visible to share it.</p></div>
          <div className="request-comments">{comments.map((comment) => <article key={comment.id}>
            <div><strong>{comment.authorName} · {comment.authorRole}</strong>
              <small>{comment.customerVisible ? 'Visible to customer' : 'Internal'} · {new Date(comment.createdAt).toLocaleString()}</small></div>
            <p>{comment.body}</p>
          </article>)}
            {comments.length === 0 && <p>No comments yet.</p>}
          </div>
          <form onSubmit={(event) => void addComment(event)}>
            <label>Comment<textarea value={commentBody} onChange={(event) => setCommentBody(event.target.value)} required minLength={1} maxLength={4000} /></label>
            <label className="org-check"><input type="checkbox" checked={customerVisible}
              onChange={(event) => setCustomerVisible(event.target.checked)} /> Visible to customer</label>
            <button className="primary-button" disabled={saving}>Add comment</button>
          </form>
        </section>

        <section className="workflow-form request-collaboration">
          <div><h4>Attachments</h4><p>Maximum size 8 MB. Uploads require an available malware scanner.</p></div>
          <form onSubmit={(event) => void uploadAttachment(event)}>
            <label>Choose file<input name="attachment" type="file" required /></label>
            <button className="secondary-button" disabled={saving}>Upload attachment</button>
          </form>
          <div className="request-suggestions">{attachments.map((attachment) => <article key={attachment.id}>
            <div><strong>{attachment.fileName}</strong>
              <small>{attachment.contentType} · {(attachment.sizeBytes / 1024).toFixed(1)} KB · {new Date(attachment.createdAt).toLocaleString()}</small></div>
            <button className="secondary-button" type="button" onClick={() => void downloadAttachment(attachment)}>Download</button>
            <button className="danger-button" type="button" disabled={saving}
              onClick={() => void deleteAttachment(attachment)}>Delete</button>
          </article>)}
            {attachments.length === 0 && <p>No attachments.</p>}
          </div>
        </section>

        <section className="workflow-form request-collaboration">
          <h4>SLA and escalation history</h4>
          <div className="request-comments">{slaEvents.map((event, index) => <article key={`${event.type}-${index}`}>
            <div><strong>{event.type} · level {event.escalationLevel}</strong>
              <small>{new Date(event.createdAt).toLocaleString()}</small></div>
            <p>{event.details}</p>
          </article>)}
            {slaEvents.length === 0 && <p>No SLA events recorded.</p>}
          </div>
        </section>

        <ActivityTimeline activities={activities} showVisibility />
        {request.status === 'CompletionSubmitted' && <>
          <form className="workflow-form" onSubmit={(event) => {
            event.preventDefault()
            void review('close', { customerSummary })
          }}>
            <h4>Approve and close</h4>
            <label>Customer-facing resolution summary
              <textarea value={customerSummary} onChange={(event) => setCustomerSummary(event.target.value)} required minLength={2} maxLength={2000} />
            </label>
            <button className="primary-button" disabled={saving}>{saving ? 'Saving...' : 'Approve and close request'}</button>
          </form>
          <form className="workflow-form" onSubmit={(event) => {
            event.preventDefault()
            void review('request-rework', { reason: reworkReason })
          }}>
            <h4>Return for additional work</h4>
            <label>Internal reason<textarea value={reworkReason} onChange={(event) => setReworkReason(event.target.value)} required minLength={2} maxLength={1000} /></label>
            <button className="secondary-button" disabled={saving}>{saving ? 'Saving...' : 'Return to technician'}</button>
          </form>
        </>}
        {request.status === 'Completed' && request.resolutionSummary &&
          <div className="detail-description"><dt>Approved resolution</dt><dd>{request.resolutionSummary}</dd></div>}
        {error && <p className="form-error">{error}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onClose}>Close</button></div>
      </article>
    </div>
  )
}

function TechnicianTable({ technicians }: { technicians: Technician[] }) {
  return <section className="panel"><div className="table-wrap"><table><thead><tr><th>Technician</th><th>Skills</th><th>Contact</th><th>Availability</th></tr></thead>
    <tbody>{technicians.map((technician) => <tr key={technician.id}><td><strong>{technician.name}</strong></td><td>{technician.skills}</td><td><small>{technician.email}<br />{technician.phone}</small></td><td><span className={`availability ${technician.isAvailable ? 'yes' : 'no'}`}>{technician.isAvailable ? 'Available' : 'Busy'}</span></td></tr>)}</tbody>
  </table></div></section>
}

function CreateRequestDialog({ customers, onClose, onCreate }: {
  customers: Customer[]
  onClose: () => void
  onCreate: (input: {
    customerId: string
    title: string
    description: string
    requestType: string
    source: string
  }) => Promise<void>
}) {
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? '')
  const [title, setTitle] = useState('')
  const [description, setDescription] = useState('')
  const [requestType, setRequestType] = useState('Incident')
  const [source, setSource] = useState('Employee')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState('')

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSubmitting(true)
    setError('')
    try { await onCreate({ customerId, title, description, requestType, source }) }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Could not create request') }
    finally { setSubmitting(false) }
  }

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <form className="dialog" onSubmit={submit} onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading"><div><p className="eyebrow">New work order</p><h3>Create service request</h3></div><button type="button" onClick={onClose}>×</button></div>
        <label>Customer<select value={customerId} onChange={(event) => setCustomerId(event.target.value)} required>{customers.map((customer) => <option value={customer.id} key={customer.id}>{customer.name}</option>)}</select></label>
        <label>Request type<select value={requestType} onChange={(event) => setRequestType(event.target.value)}><option>Incident</option><option>Service Request</option></select></label>
        <label>Source<select value={source} onChange={(event) => setSource(event.target.value)}><option>Employee</option><option>Phone</option><option>Email</option></select></label>
        <label>Issue title<input value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Office network outage" required /></label>
        <label>Description<textarea value={description} onChange={(event) => setDescription(event.target.value)} placeholder="Describe the problem, affected area, and urgency..." required /></label>
        {error && <p className="form-error">{error}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onClose}>Cancel</button><button type="submit" className="primary-button" disabled={submitting}>{submitting ? 'Analyzing...' : 'Create & triage'}</button></div>
      </form>
    </div>
  )
}

export default App
