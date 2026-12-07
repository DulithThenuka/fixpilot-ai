import { useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import './App.css'

type AuthUser = {
  name: string
  email: string
  role: string
  organizationName: string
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
  const [loginError, setLoginError] = useState('')

  if (!token || !user) {
    return <Login onSuccess={(nextToken, nextUser) => {
      localStorage.setItem('fixpilot_token', nextToken)
      localStorage.setItem('fixpilot_user', JSON.stringify(nextUser))
      setToken(nextToken)
      setUser(nextUser)
    }} error={loginError} setError={setLoginError} />
  }

  if (user.role === 'Customer') {
    return <CustomerPortal user={user} token={token} onLogout={() => {
      localStorage.removeItem('fixpilot_token')
      localStorage.removeItem('fixpilot_user')
      setToken('')
      setUser(null)
    }} />
  }

  return <Workspace user={user} token={token} onLogout={() => {
    localStorage.removeItem('fixpilot_token')
    localStorage.removeItem('fixpilot_user')
    setToken('')
    setUser(null)
  }} />
}

function Login({ onSuccess, error, setError }: {
  onSuccess: (token: string, user: AuthUser) => void
  error: string
  setError: (message: string) => void
}) {
  const [email, setEmail] = useState('admin@fixpilot.ai')
  const [password, setPassword] = useState('demo123')
  const [loading, setLoading] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setLoading(true)
    setError('')
    try {
      const response = await fetch(`${apiUrl}/api/auth/login`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ email, password }),
      })
      if (!response.ok) throw new Error('Invalid email or password')
      const result = await response.json()
      onSuccess(result.token, result.user)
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
          <p className="eyebrow">Welcome back</p>
          <h2>Sign in to your workspace</h2>
          <label>Email address<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} required /></label>
          <label>Password<input type="password" value={password} onChange={(event) => setPassword(event.target.value)} required /></label>
          {error && <p className="form-error">{error}</p>}
          <button className="primary-button" type="submit" disabled={loading}>{loading ? 'Signing in...' : 'Sign in'}</button>
            <div className="demo-switch">
              <button type="button" onClick={() => { setEmail('admin@fixpilot.ai'); setPassword('demo123') }}>Operations account</button>
              <button type="button" onClick={() => { setEmail('facilities@harborview.com'); setPassword('demo123') }}>Customer account</button>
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

function CustomerPortal({ user, token, onLogout }: {
  user: AuthUser
  token: string
  onLogout: () => void
}) {
  const [summary, setSummary] = useState<PortalSummary | null>(null)
  const [requests, setRequests] = useState<PortalRequest[]>([])
  const [showCreate, setShowCreate] = useState(false)
  const [selected, setSelected] = useState<PortalRequest | null>(null)
  const [notice, setNotice] = useState('')
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }

  async function refresh() {
    const [summaryResponse, requestResponse] = await Promise.all([
      fetch(`${apiUrl}/api/customer-portal/summary`, { headers }),
      fetch(`${apiUrl}/api/customer-portal/requests`, { headers }),
    ])
    if (summaryResponse.ok) setSummary(await summaryResponse.json())
    if (requestResponse.ok) setRequests(await requestResponse.json())
  }

  useEffect(() => { refresh() }, [token])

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

function Workspace({ user, token, onLogout }: { user: AuthUser; token: string; onLogout: () => void }) {
  const [page, setPage] = useState('Overview')
  const [dashboard, setDashboard] = useState<Dashboard | null>(null)
  const [requests, setRequests] = useState<ServiceRequest[]>([])
  const [customers, setCustomers] = useState<Customer[]>([])
  const [technicians, setTechnicians] = useState<Technician[]>([])
  const [showCreate, setShowCreate] = useState(false)
  const [notice, setNotice] = useState('')
  const headers = { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' }

  async function refresh() {
    const [dashboardResponse, requestResponse, customerResponse, technicianResponse] = await Promise.all([
      fetch(`${apiUrl}/api/dashboard`, { headers }),
      fetch(`${apiUrl}/api/requests`, { headers }),
      fetch(`${apiUrl}/api/customers`, { headers }),
      fetch(`${apiUrl}/api/technicians`, { headers }),
    ])
    if (dashboardResponse.ok) setDashboard(await dashboardResponse.json())
    if (requestResponse.ok) setRequests(await requestResponse.json())
    if (customerResponse.ok) setCustomers(await customerResponse.json())
    if (technicianResponse.ok) setTechnicians(await technicianResponse.json())
  }

  useEffect(() => { refresh() }, [token])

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
        <nav>
          {['Overview', 'Service Requests', 'Customers', 'Technicians'].map((item) =>
            <button className={page === item ? 'active' : ''} key={item} onClick={() => setPage(item)}>
              <span>{item === 'Overview' ? '◫' : item === 'Service Requests' ? '▤' : item === 'Customers' ? '♙' : '◆'}</span>{item}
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
          {page !== 'Technicians' && page !== 'Customers' &&
            <button className="primary-button" onClick={() => setShowCreate(true)}>+ New request</button>}
        </header>
        {notice && <div className="notice" onClick={() => setNotice('')}>{notice}<span>×</span></div>}

        {page === 'Overview' && <Overview dashboard={dashboard} requests={requests} />}
        {page === 'Service Requests' && <RequestTable requests={requests} technicians={technicians} onAssign={assignRequest} onStatus={updateStatus} />}
        {page === 'Customers' && <CustomerTable customers={customers} />}
        {page === 'Technicians' && <TechnicianTable technicians={technicians} />}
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
