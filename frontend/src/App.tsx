import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { OrganizationAdmin } from './OrganizationAdmin'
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
  email: string
  phone: string
  address: string
}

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
  aiSummary: string
  aiConfidence: number
  customer: { id: string; name: string } | null
  assignedTechnician: { id: string; name: string } | null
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
      setError(reason instanceof Error ? reason.message : 'Unable to sign in')
    } finally {
      setLoading(false)
    }
  }

  return (
    <main className="login-page">
      <section className="login-brand">
        <div className="brand-lockup"><span className="brand-mark">FP</span><strong>FixPilot AI</strong></div>
        <div className="login-message">
          <p className="eyebrow">Field operations, reimagined</p>
          <h1>Resolve every service request with confidence.</h1>
          <p>Classify issues, dispatch the right technician, and keep customers informed from one workspace.</p>
        </div>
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
      {selected && <PortalRequestDialog request={selected} onClose={() => setSelected(null)} />}
    </div>
  )
}

function formatStatus(status: string) {
  return status === 'InProgress' ? 'In progress' : status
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

function PortalRequestDialog({ request, onClose }: { request: PortalRequest; onClose: () => void }) {
  const steps = ['New', 'Triaged', 'Assigned', 'InProgress', 'Completed']
  const normalized = request.status === 'New' ? 'New'
    : request.status === 'Triaged' ? 'Triaged'
    : request.status === 'Assigned' ? 'Assigned'
    : request.status === 'InProgress' ? 'InProgress'
    : request.status === 'Completed' ? 'Completed'
    : 'Triaged'
  const currentStep = steps.indexOf(normalized)

  return (
    <div className="dialog-backdrop" onMouseDown={onClose}>
      <article className="dialog portal-detail" onMouseDown={(event) => event.stopPropagation()}>
        <div className="dialog-heading"><div><p className="eyebrow">{request.reference}</p><h3>{request.title}</h3></div><button type="button" onClick={onClose}>×</button></div>
        <div className="detail-status">
          {['Submitted', 'Triaged', 'Assigned', 'Working', 'Completed'].map((label, index) => (
            <div className={index <= currentStep ? 'complete' : ''} key={label}><span>{index + 1}</span><small>{label}</small></div>
          ))}
        </div>
        <dl className="detail-grid">
          <div><dt>Category</dt><dd>{request.category}</dd></div>
          <div><dt>Priority</dt><dd>{request.priority}</dd></div>
          <div><dt>Status</dt><dd>{formatStatus(request.status)}</dd></div>
          <div><dt>Technician</dt><dd>{request.assignedTechnician ?? 'Awaiting assignment'}</dd></div>
        </dl>
        <div className="detail-description"><dt>Description</dt><dd>{request.description}</dd></div>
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
  const [showCreate, setShowCreate] = useState(false)
  const [notice, setNotice] = useState('')
  const [workspaceError, setWorkspaceError] = useState('')
  const [switchingWorkspace, setSwitchingWorkspace] = useState(false)
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }

  const refresh = useCallback(async () => {
    const requestHeaders = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }
    const [dashboardResponse, requestResponse, customerResponse, technicianResponse] = await Promise.all([
      fetch(`${apiUrl}/api/dashboard`, { headers: requestHeaders }),
      fetch(`${apiUrl}/api/requests`, { headers: requestHeaders }),
      fetch(`${apiUrl}/api/customers`, { headers: requestHeaders }),
      fetch(`${apiUrl}/api/technicians`, { headers: requestHeaders }),
    ])
    if (dashboardResponse.ok) setDashboard(await dashboardResponse.json())
    if (requestResponse.ok) setRequests(await requestResponse.json())
    if (customerResponse.ok) setCustomers(await customerResponse.json())
    if (technicianResponse.ok) setTechnicians(await technicianResponse.json())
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
    await fetch(`${apiUrl}/api/requests/${requestId}/assign`, {
      method: 'PATCH', headers, body: JSON.stringify({ technicianId }),
    })
    setNotice('Technician assigned')
    await refresh()
  }

  async function updateStatus(requestId: string, status: string) {
    await fetch(`${apiUrl}/api/requests/${requestId}/status`, {
      method: 'PATCH', headers, body: JSON.stringify({ status }),
    })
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
        {workspaceError && <p className="workspace-error">{workspaceError}</p>}
        <nav>
          {['Overview', 'Service Requests', 'Customers', 'Technicians', ...(user.role === 'Admin' || user.role === 'Owner' ? ['Organization'] : [])].map((item) =>
            <button className={page === item ? 'active' : ''} key={item} onClick={() => setPage(item)}>
              <span>{item === 'Overview' ? '◫' : item === 'Service Requests' ? '▤' : item === 'Customers' ? '♙' : item === 'Organization' ? '⚙' : '◆'}</span>{item}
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
        {page === 'Service Requests' && <RequestTable requests={requests} technicians={technicians} onAssign={assignRequest} onStatus={updateStatus} />}
        {page === 'Customers' && <CustomerTable customers={customers} />}
        {page === 'Technicians' && <TechnicianTable technicians={technicians} />}
        {page === 'Organization' && <OrganizationAdmin key={user.organizationId} token={token} onProfileChanged={onOrganizationChanged} />}
      </main>

      {showCreate && <CreateRequestDialog customers={customers} onClose={() => setShowCreate(false)} onCreate={createRequest} />}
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

function RequestTable({ requests, technicians, onAssign, onStatus, compact = false }: {
  requests: ServiceRequest[]
  technicians: Technician[]
  onAssign?: (requestId: string, technicianId: string) => void
  onStatus?: (requestId: string, status: string) => void
  compact?: boolean
}) {
  if (!requests.length) return <div className="empty-state"><strong>No service requests yet</strong><span>Create the first one to start the workflow.</span></div>
  return (
    <div className="table-wrap">
      <table>
        <thead><tr><th>Request</th><th>Customer</th><th>Priority</th><th>Status</th>{!compact && <th>Technician</th>}</tr></thead>
        <tbody>{requests.map((request) => (
          <tr key={request.id}>
            <td><strong>{request.title}</strong><small>{request.reference} · {request.category}</small></td>
            <td>{request.customer?.name ?? '—'}</td>
            <td><span className={`badge priority-${request.priority.toLowerCase()}`}>{request.priority}</span></td>
            <td>{onStatus
              ? <select className="inline-select" value={request.status} onChange={(event) => onStatus(request.id, event.target.value)}>
                  {['New','Triaged','Assigned','InProgress','OnHold','Completed','Cancelled'].map((status) => <option key={status}>{status}</option>)}
                </select>
              : <span className="status-text">{request.status}</span>}</td>
            {!compact && <td>{onAssign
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
