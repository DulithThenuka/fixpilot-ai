import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { OrganizationAdmin } from './OrganizationAdmin'
import { CustomerCrm } from './CustomerCrm'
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
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  aiSummary: string
  aiConfidence: number
  resolutionSummary: string | null
  customer: { id: string; name: string } | null
  assignedTechnician: { id: string; name: string } | null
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

  function signOut() {
    localStorage.removeItem('fixpilot_token')
    localStorage.removeItem('fixpilot_user')
    localStorage.removeItem('fixpilot_workspaces')
    setToken('')
    setUser(null)
    setWorkspaces([])
  }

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
  const [mode, setMode] = useState<'login' | 'register' | 'invite'>(inviteFromUrl ? 'invite' : 'login')
  const [email, setEmail] = useState('admin@fixpilot.ai')
  const [password, setPassword] = useState('demo123')
  const [inviteToken, setInviteToken] = useState(inviteFromUrl)
  const [ownerName, setOwnerName] = useState('')
  const [organizationName, setOrganizationName] = useState('')
  const [organizationSlug, setOrganizationSlug] = useState('')
  const [businessType, setBusinessType] = useState('')
  const [contactEmail, setContactEmail] = useState('')
  const [phone, setPhone] = useState('')
  const [address, setAddress] = useState('')
  const [timeZoneId, setTimeZoneId] = useState('Asia/Colombo')
  const [loading, setLoading] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setLoading(true)
    setError('')
    try {
      const endpoint = mode === 'login'
        ? '/api/auth/login'
        : mode === 'register'
          ? '/api/organization/register'
          : '/api/auth/accept-invitation'
      const body = mode === 'login'
        ? { email, password }
        : mode === 'register'
          ? { name: organizationName, slug: organizationSlug, businessType, contactEmail: contactEmail || null, phone, address, timeZoneId, ownerName, ownerEmail: email, password }
          : { token: inviteToken, name: ownerName, password }
      const response = await fetch(`${apiUrl}${endpoint}`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(body),
      })
      const result = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(result?.message ?? (mode === 'login' ? 'Invalid email or password.' : 'The request could not be completed.'))
      onSuccess(result as AuthSession)
      window.history.replaceState(null, '', window.location.pathname)
    } catch (reason) {
      setError(reason instanceof TypeError
        ? 'Cannot reach the FixPilot API. Start the app services with "docker compose up --build", then try again.'
        : reason instanceof Error ? reason.message : 'Unable to sign in')
    } finally {
      setLoading(false)
    }
  }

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
          <p className="eyebrow">{mode === 'login' ? 'Welcome back' : mode === 'register' ? 'New workspace' : 'Team invitation'}</p>
          <h2>{mode === 'login' ? 'Sign in to your workspace' : mode === 'register' ? 'Create your organization' : 'Accept your invitation'}</h2>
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
          {(mode === 'login' || mode === 'register') &&
            <label>Email address<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>}
          {mode === 'invite' && <label>Existing account email<input value="Uses the email on the invitation" readOnly /></label>}
          <label>Password<input type="password" value={password} onChange={(event) => setPassword(event.target.value)} required minLength={mode === 'login' ? undefined : 12} autoComplete={mode === 'login' ? 'current-password' : 'new-password'} /></label>
          {error && <p className="form-error">{error}</p>}
          <button className="primary-button" type="submit" disabled={loading}>{loading ? 'Please wait...' : mode === 'login' ? 'Sign in' : mode === 'register' ? 'Create workspace' : 'Accept invitation'}</button>
          {mode === 'login' && <div className="demo-switch">
              <button type="button" onClick={() => { setEmail('admin@fixpilot.ai'); setPassword('demo123') }}>Operations account</button>
              <button type="button" onClick={() => { setEmail('facilities@harborview.com'); setPassword('demo123') }}>Customer account</button>
            </div>}
          <div className="login-mode-switch">
            {mode !== 'login' && <button type="button" onClick={() => { setMode('login'); setError('') }}>Back to sign in</button>}
            {mode === 'login' && <>
              <button type="button" onClick={() => { setMode('register'); setPassword(''); setError('') }}>Create an organization</button>
              <button type="button" onClick={() => { setMode('invite'); setPassword(''); setError('') }}>Accept a team invitation</button>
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
  status: string
  priority: string
  createdAt: string
  updatedAt: string
  assignedTechnician: string | null
  resolutionSummary: string | null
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
          <button onClick={onLogout}>Sign out</button>
        </div>
      </header>

      <main className="portal-content">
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
      </main>

      {showCreate && <PortalCreateDialog onClose={() => setShowCreate(false)} onCreate={createRequest} />}
      {selected && <PortalRequestDialog request={selected} token={token} onClose={() => setSelected(null)} />}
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
          <button onClick={onLogout}>Sign out</button>
        </div>
      </header>
      <main className="portal-content">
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

function PortalRequestDialog({ request, token, onClose }: {
  request: PortalRequest
  token: string
  onClose: () => void
}) {
  const [activities, setActivities] = useState<RequestActivity[]>([])
  const [activityError, setActivityError] = useState('')

  useEffect(() => {
    let active = true
    fetch(`${apiUrl}/api/customer-portal/requests/${request.id}/activity`, {
      headers: { Authorization: `Bearer ${token}` },
    })
      .then(async (response) => {
        if (!response.ok)
          throw new Error('Could not load request updates.')
        return response.json() as Promise<RequestActivity[]>
      })
      .then((items) => { if (active) setActivities(items) })
      .catch((reason: unknown) => {
        if (active)
          setActivityError(reason instanceof Error ? reason.message : 'Could not load request updates.')
      })
    return () => { active = false }
  }, [request.id, token])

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
          <div><dt>Priority</dt><dd>{request.priority}</dd></div>
          <div><dt>Status</dt><dd>{formatStatus(request.status)}</dd></div>
          <div><dt>Technician</dt><dd>{request.assignedTechnician ?? 'Awaiting assignment'}</dd></div>
        </dl>
        <div className="detail-description"><dt>Description</dt><dd>{request.description}</dd></div>
        {request.resolutionSummary && <div className="detail-description"><dt>Resolution</dt><dd>{request.resolutionSummary}</dd></div>}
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

  async function createRequest(input: { customerId: string; title: string; description: string }) {
    const response = await fetch(`${apiUrl}/api/requests`, {
      method: 'POST', headers,
      body: JSON.stringify({ customerId: input.customerId, title: input.title, description: input.description }),
    })
    if (!response.ok) throw new Error('Could not create the request')
    setShowCreate(false)
    setNotice('Request created and AI triage completed')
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
          {['Overview', 'Service Requests', 'Customers', 'Technicians', ...(user.role === 'Admin' || user.role === 'Owner' ? ['Organization'] : [])].map((item) =>
            <button type="button" className={page === item ? 'active' : ''} aria-pressed={page === item} key={item} onClick={() => setPage(item)}>
              <span aria-hidden="true">{item === 'Overview' ? 'OV' : item === 'Service Requests' ? 'SR' : item === 'Customers' ? 'CU' : item === 'Organization' ? 'OR' : 'TE'}</span>{item}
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
          {page !== 'Technicians' && page !== 'Customers' && page !== 'Organization' &&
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
  const [customerSummary, setCustomerSummary] = useState(request.resolutionSummary ?? '')
  const [reworkReason, setReworkReason] = useState('')
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)

  useEffect(() => {
    let active = true
    fetch(`${apiUrl}/api/requests/${request.id}/activity`, {
      headers: { Authorization: `Bearer ${token}` },
    })
      .then(async (response) => {
        if (!response.ok)
          throw new Error('Could not load request history.')
        return response.json() as Promise<RequestActivity[]>
      })
      .then((items) => { if (active) setActivities(items) })
      .catch((reason: unknown) => {
        if (active)
          setError(reason instanceof Error ? reason.message : 'Could not load request history.')
      })
    return () => { active = false }
  }, [request.id, token])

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
          <div><dt>Priority</dt><dd>{request.priority}</dd></div>
          <div><dt>Category</dt><dd>{request.category}</dd></div>
        </dl>
        <div className="detail-description"><dt>Issue</dt><dd>{request.description}</dd></div>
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

function CustomerTable({ customers }: { customers: Customer[] }) {
  return <section className="panel"><div className="table-wrap"><table><thead><tr><th>Customer</th><th>Email</th><th>Phone</th><th>Address</th></tr></thead>
    <tbody>{customers.map((customer) => <tr key={customer.id}><td><strong>{customer.name}</strong></td><td>{customer.email}</td><td>{customer.phone}</td><td>{customer.address}</td></tr>)}</tbody>
  </table></div></section>
}

function TechnicianTable({ technicians }: { technicians: Technician[] }) {
  return <section className="panel"><div className="table-wrap"><table><thead><tr><th>Technician</th><th>Skills</th><th>Contact</th><th>Availability</th></tr></thead>
    <tbody>{technicians.map((technician) => <tr key={technician.id}><td><strong>{technician.name}</strong></td><td>{technician.skills}</td><td><small>{technician.email}<br />{technician.phone}</small></td><td><span className={`availability ${technician.isAvailable ? 'yes' : 'no'}`}>{technician.isAvailable ? 'Available' : 'Busy'}</span></td></tr>)}</tbody>
  </table></div></section>
}

function CreateRequestDialog({ customers, onClose, onCreate }: {
  customers: Customer[]
  onClose: () => void
  onCreate: (input: { customerId: string; title: string; description: string }) => Promise<void>
}) {
  const [customerId, setCustomerId] = useState(customers[0]?.id ?? '')
  const [title, setTitle] = useState('')
  const [description, setDescription] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState('')

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSubmitting(true)
    setError('')
    try { await onCreate({ customerId, title, description }) }
    catch (reason) { setError(reason instanceof Error ? reason.message : 'Could not create request') }
    finally { setSubmitting(false) }
  }

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <form className="dialog" onSubmit={submit} onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading"><div><p className="eyebrow">New work order</p><h3>Create service request</h3></div><button type="button" onClick={onClose}>×</button></div>
        <label>Customer<select value={customerId} onChange={(event) => setCustomerId(event.target.value)} required>{customers.map((customer) => <option value={customer.id} key={customer.id}>{customer.name}</option>)}</select></label>
        <label>Issue title<input value={title} onChange={(event) => setTitle(event.target.value)} placeholder="e.g. Office network outage" required /></label>
        <label>Description<textarea value={description} onChange={(event) => setDescription(event.target.value)} placeholder="Describe the problem, affected area, and urgency..." required /></label>
        {error && <p className="form-error">{error}</p>}
        <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onClose}>Cancel</button><button type="submit" className="primary-button" disabled={submitting}>{submitting ? 'Analyzing...' : 'Create & triage'}</button></div>
      </form>
    </div>
  )
}

export default App
