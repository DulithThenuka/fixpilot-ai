import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import './CustomerCrm.css'

type Customer = {
  id: string
  reference: string
  type: number
  name: string
  email: string | null
  phone: string | null
  address: string
  billingAddress: string | null
  industry: string | null
  status: number
  preferredLanguage: string | null
  preferredCommunicationMethod: string | null
  createdAt: string
}

type CustomerPage = { items: Customer[]; totalCount: number; page: number; pageSize: number }
type Duplicate = { id: string; reference: string; name: string; email: string | null; phone: string | null }
type Contact = {
  id: string; firstName: string; lastName: string; jobTitle: string | null
  department: string | null; email: string | null; phone: string | null
  role: string; preferredCommunicationMethod: string; isPrimary: boolean
}
type Site = {
  id: string; name: string; code: string | null; address: string; city: string
  country: string; contactPerson: string | null; contactNumber: string | null
  operatingHours: string | null; accessInstructions: string | null
}
type HistoryItem = {
  id: string; reference: string; title: string; category: string
  status: number; priority: number; createdAt: string; resolutionSummary: string | null
}
type Note = { id: string; body: string; visibility: number; createdAt: string }
type Interaction = {
  id: string; channel: string; subject: string; summary: string; outcome: string | null
  occurredAt: string; followUpAt: string | null
}
type Complaint = {
  id: string; reference: string; category: string; description: string
  priority: number; status: number; resolution: string | null; createdAt: string
}
type Feedback = {
  id: string; serviceRequestId: string; rating: number
  netPromoterScore: number | null; comment: string | null; createdAt: string
}
type Tag = { id: string; name: string }
type PortalAccess = { userId: string; name: string; email: string; contactId: string | null }
type ProfileData = {
  contacts: Contact[]
  sites: Site[]
  history: HistoryItem[]
  notes: Note[]
  interactions: Interaction[]
  complaints: Complaint[]
  feedback: Feedback[]
  tags: Tag[]
  portalAccess: PortalAccess[]
}

type ApiFailure = { message?: string; duplicates?: Duplicate[] }

class CustomerApiError extends Error {
  readonly status: number
  readonly payload: ApiFailure

  constructor(message: string, status: number, payload: ApiFailure) {
    super(message)
    this.status = status
    this.payload = payload
  }
}

type CustomerInput = {
  name: string
  type: number
  email: string | null
  phone: string | null
  address: string
  billingAddress: string | null
  industry: string | null
  preferredLanguage: string | null
  preferredCommunicationMethod: string | null
  confirmPotentialDuplicate: boolean
}

type CustomerCrmProps = { token: string; onChanged: () => Promise<void> }

const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'
const tabNames = ['Overview', 'Contacts', 'Sites', 'Service history', 'Complaints', 'Communications', 'Notes', 'Feedback'] as const
type TabName = typeof tabNames[number]

function customerType(value: number) {
  return value === 0 ? 'Individual' : 'Corporate'
}

function customerStatus(value: number) {
  return ['Active', 'Inactive', 'Former'][value] ?? 'Unknown'
}

function complaintStatus(value: number) {
  return ['Submitted', 'Open', 'Assigned', 'Under investigation', 'Resolved', 'Closed', 'Reopened'][value] ?? 'Unknown'
}

function complaintPriority(value: number) {
  return ['Low', 'Medium', 'High'][value] ?? 'Medium'
}

function requestStatus(value: number) {
  return ['New', 'Triaged', 'Assigned', 'In progress', 'On hold', 'Completed', 'Cancelled', 'Completion submitted'][value] ?? 'Unknown'
}

function requestPriority(value: number) {
  return ['Low', 'Medium', 'High', 'Critical'][value] ?? 'Medium'
}

function dateLabel(value: string) {
  return new Date(value).toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' })
}

function CustomerCrm({ token, onChanged }: CustomerCrmProps) {
  const [customers, setCustomers] = useState<Customer[]>([])
  const [total, setTotal] = useState(0)
  const [search, setSearch] = useState('')
  const [typeFilter, setTypeFilter] = useState('')
  const [statusFilter, setStatusFilter] = useState('')
  const [industryFilter, setIndustryFilter] = useState('')
  const [selected, setSelected] = useState<Customer | null>(null)
  const [profile, setProfile] = useState<ProfileData | null>(null)
  const [tab, setTab] = useState<TabName>('Overview')
  const [loading, setLoading] = useState(false)
  const [profileLoading, setProfileLoading] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [editor, setEditor] = useState<'new' | 'edit' | null>(null)
  const [importOpen, setImportOpen] = useState(false)
  const [, setBusy] = useState(false)

  const api = useCallback(async <T,>(path: string, init: RequestInit = {}): Promise<T> => {
    const headers = new Headers(init.headers)
    headers.set('Authorization', `Bearer ${token}`)
    if (init.body && !(init.body instanceof FormData))
      headers.set('Content-Type', 'application/json')
    const response = await fetch(`${apiUrl}${path}`, { ...init, headers })
    if (!response.ok) {
      const payload = await response.json().catch(() => ({})) as ApiFailure
      throw new CustomerApiError(payload.message ?? `The CRM request failed (HTTP ${response.status}).`, response.status, payload)
    }
    if (response.status === 204)
      return undefined as T
    return await response.json() as T
  }, [token])

  const refreshCustomers = useCallback(async () => {
    setLoading(true)
    try {
      const params = new URLSearchParams({ pageSize: '100' })
      if (search.trim()) params.set('search', search.trim())
      if (typeFilter) params.set('type', typeFilter)
      if (statusFilter) params.set('status', statusFilter)
      if (industryFilter.trim()) params.set('industry', industryFilter.trim())
      const result = await api<CustomerPage>(`/api/customers?${params}`)
      setCustomers(result.items)
      setTotal(result.totalCount)
      setError('')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load customers.')
    } finally {
      setLoading(false)
    }
  }, [api, industryFilter, search, statusFilter, typeFilter])

  const refreshProfile = useCallback(async (customerId: string) => {
    setProfileLoading(true)
    try {
      const paths = [
        'contacts', 'sites', 'history', 'notes', 'interactions',
        'complaints', 'feedback', 'tags', 'portal-access',
      ]
      const values = await Promise.all(paths.map((path) =>
        api<unknown[]>(`/api/customers/${customerId}/${path}`)))
      setProfile({
        contacts: values[0] as Contact[],
        sites: values[1] as Site[],
        history: values[2] as HistoryItem[],
        notes: values[3] as Note[],
        interactions: values[4] as Interaction[],
        complaints: values[5] as Complaint[],
        feedback: values[6] as Feedback[],
        tags: values[7] as Tag[],
        portalAccess: values[8] as PortalAccess[],
      })
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load this customer profile.')
    } finally {
      setProfileLoading(false)
    }
  }, [api])

  useEffect(() => { void refreshCustomers() }, [refreshCustomers])
  useEffect(() => {
    if (selected)
      void refreshProfile(selected.id)
    else
      setProfile(null)
  }, [refreshProfile, selected])

  async function saveCustomer(input: CustomerInput) {
    const isEditing = editor === 'edit' && selected
    const response = await api<{ customer: Customer }>(
      isEditing ? `/api/customers/${selected.id}` : '/api/customers',
      { method: isEditing ? 'PUT' : 'POST', body: JSON.stringify(input) })
    const customer = response.customer
    setSelected(customer)
    setEditor(null)
    setNotice(isEditing ? 'Customer profile updated.' : 'Customer added to the directory.')
    await refreshCustomers()
    await refreshProfile(customer.id)
    await onChanged()
    return customer
  }

  async function exportCustomers() {
    setError('')
    try {
      const params = new URLSearchParams()
      if (search.trim()) params.set('search', search.trim())
      if (typeFilter) params.set('type', typeFilter)
      if (statusFilter) params.set('status', statusFilter)
      if (industryFilter.trim()) params.set('industry', industryFilter.trim())
      const response = await fetch(`${apiUrl}/api/customers/export?${params}`, {
        headers: { Authorization: `Bearer ${token}` },
      })
      if (!response.ok)
        throw new Error(`Customer export failed (HTTP ${response.status}).`)
      const blob = await response.blob()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = 'customers.csv'
      link.click()
      URL.revokeObjectURL(url)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not export customers.')
    }
  }

  async function updateCustomerStatus(customer: Customer, status: number) {
    try {
      const updated = await api<Customer>(`/api/customers/${customer.id}/status`, {
        method: 'PATCH',
        body: JSON.stringify({ status }),
      })
      setSelected(updated)
      setNotice(`Customer status changed to ${customerStatus(status)}.`)
      await refreshCustomers()
      await onChanged()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update customer status.')
    }
  }

  async function runMutation(action: () => Promise<unknown>, message: string) {
    setBusy(true)
    setError('')
    try {
      await action()
      setNotice(message)
      if (selected) await refreshProfile(selected.id)
      await refreshCustomers()
      await onChanged()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The CRM change could not be saved.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="crm-view">
      {notice && <div className="crm-notice" role="status">{notice}<button type="button" aria-label="Dismiss" onClick={() => setNotice('')}>×</button></div>}
      {error && <div className="crm-error" role="alert">{error}<button type="button" aria-label="Dismiss" onClick={() => setError('')}>×</button></div>}

      <section className="crm-summary">
        <div><span>Customer records</span><strong>{total}</strong><small>Within this workspace</small></div>
        <div><span>Individual</span><strong>{customers.filter((item) => item.type === 0).length}</strong><small>In the current list</small></div>
        <div><span>Corporate</span><strong>{customers.filter((item) => item.type === 1).length}</strong><small>In the current list</small></div>
      </section>

      <section className="crm-directory panel">
        <div className="crm-directory-heading">
          <div><p className="eyebrow">Customer relationship management</p><h3>Customer directory</h3></div>
          <div className="crm-actions">
            <button type="button" className="secondary-button" onClick={() => setImportOpen(true)}>Import CSV</button>
            <button type="button" className="secondary-button" onClick={() => void exportCustomers()}>Export CSV</button>
            <button type="button" className="primary-button" onClick={() => setEditor('new')}>+ Add customer</button>
          </div>
        </div>
        <div className="crm-filters">
          <label>Search<input value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Name, email or customer ID" /></label>
          <label>Type<select value={typeFilter} onChange={(event) => setTypeFilter(event.target.value)}><option value="">All types</option><option value="0">Individual</option><option value="1">Corporate</option></select></label>
          <label>Status<select value={statusFilter} onChange={(event) => setStatusFilter(event.target.value)}><option value="">All statuses</option><option value="0">Active</option><option value="1">Inactive</option><option value="2">Former</option></select></label>
          <label>Industry<input value={industryFilter} onChange={(event) => setIndustryFilter(event.target.value)} placeholder="Any industry" /></label>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Customer</th><th>Type</th><th>Industry</th><th>Contact</th><th>Status</th><th>Added</th></tr></thead>
            <tbody>{customers.map((customer) =>
              <tr key={customer.id} className={selected?.id === customer.id ? 'crm-selected-row' : ''}>
                <td><button type="button" className="crm-customer-link" onClick={() => { setSelected(customer); setTab('Overview'); setError('') }}>
                  <strong>{customer.name}</strong><small>{customer.reference}</small></button></td>
                <td>{customerType(customer.type)}</td><td>{customer.industry ?? '—'}</td>
                <td><span>{customer.email ?? 'No email'}</span><small>{customer.phone ?? 'No phone'}</small></td>
                <td><span className={`crm-status crm-customer-status-${customer.status}`}>{customerStatus(customer.status)}</span></td>
                <td>{dateLabel(customer.createdAt)}</td>
              </tr>)}
              {!loading && customers.length === 0 && <tr><td colSpan={6}><div className="crm-empty"><strong>No customers match these filters.</strong><span>Adjust your search or add a new customer.</span></div></td></tr>}
              {loading && <tr><td colSpan={6}><div className="crm-empty">Loading customer records…</div></td></tr>}
            </tbody>
          </table>
        </div>
        <p className="crm-count">Showing {customers.length} of {total} customer records</p>
      </section>

      {selected && <section className="crm-profile panel">
        <div className="crm-profile-header">
          <div className="crm-profile-identity">
            <span className="crm-customer-avatar">{selected.name.trim().slice(0, 1).toUpperCase()}</span>
            <div><p className="eyebrow">{selected.reference} · {customerType(selected.type)}</p><h3>{selected.name}</h3>
              <span>{selected.industry ?? 'Industry not set'} · Customer since {dateLabel(selected.createdAt)}</span></div>
          </div>
          <div className="crm-actions">
            <select aria-label="Customer status" value={selected.status} onChange={(event) => void updateCustomerStatus(selected, Number(event.target.value))}>
              <option value={0}>Active</option><option value={1}>Inactive</option><option value={2}>Former</option>
            </select>
            <button type="button" className="secondary-button" onClick={() => setEditor('edit')}>Edit profile</button>
            <button type="button" className="crm-close-profile" onClick={() => setSelected(null)} aria-label="Close customer profile">×</button>
          </div>
        </div>
        <div className="crm-tabs" role="tablist" aria-label="Customer profile sections">
          {tabNames.map((name) => <button key={name} type="button" role="tab" aria-selected={tab === name} className={tab === name ? 'active' : ''} onClick={() => setTab(name)}>{name}</button>)}
        </div>
        <div className="crm-profile-body">
          {profileLoading && <div className="crm-empty">Loading customer profile…</div>}
          {!profileLoading && profile && <>
            {tab === 'Overview' && <OverviewPanel customer={selected} profile={profile} onAddTag={(name) => void runMutation(
              () => api(`/api/customers/${selected.id}/tags`, { method: 'POST', body: JSON.stringify({ name }) }),
              'Customer tag added.')} onRemoveTag={(id) => void runMutation(
              () => api(`/api/customers/${selected.id}/tags/${id}`, { method: 'DELETE' }),
              'Customer tag removed.')} />}
            {tab === 'Contacts' && <ContactsPanel customerId={selected.id} contacts={profile.contacts} api={api} runMutation={runMutation} />}
            {tab === 'Sites' && <SitesPanel customerId={selected.id} sites={profile.sites} api={api} runMutation={runMutation} />}
            {tab === 'Service history' && <HistoryPanel history={profile.history} />}
            {tab === 'Complaints' && <ComplaintsPanel customerId={selected.id} complaints={profile.complaints} history={profile.history} api={api} runMutation={runMutation} />}
            {tab === 'Communications' && <CommunicationsPanel customerId={selected.id} items={profile.interactions} contacts={profile.contacts} history={profile.history} api={api} runMutation={runMutation} />}
            {tab === 'Notes' && <NotesPanel customerId={selected.id} items={profile.notes} contacts={profile.contacts} sites={profile.sites} api={api} runMutation={runMutation} />}
            {tab === 'Feedback' && <FeedbackPanel items={profile.feedback} />}
          </>}
        </div>
      </section>}

      {editor && <CustomerEditor
        initial={editor === 'edit' ? selected : null}
        onCancel={() => setEditor(null)}
        onSave={saveCustomer}
      />}
      {importOpen && <CustomerImportDialog
        token={token}
        onClose={() => setImportOpen(false)}
        onImported={async () => {
          setImportOpen(false)
          setNotice('Customer import completed.')
          await refreshCustomers()
          await onChanged()
        }}
      />}
    </div>
  )
}

function OverviewPanel({ customer, profile, onAddTag, onRemoveTag }: {
  customer: Customer
  profile: ProfileData
  onAddTag: (name: string) => void
  onRemoveTag: (id: string) => void
}) {
  const [tagName, setTagName] = useState('')
  return (
    <div className="crm-overview-grid">
      <section className="crm-overview-card">
        <p className="eyebrow">Customer information</p>
        <dl className="crm-detail-list">
          <div><dt>Email</dt><dd>{customer.email ?? 'Not provided'}</dd></div>
          <div><dt>Phone</dt><dd>{customer.phone ?? 'Not provided'}</dd></div>
          <div><dt>Service address</dt><dd>{customer.address || 'Not provided'}</dd></div>
          <div><dt>Billing address</dt><dd>{customer.billingAddress ?? 'Same as service address'}</dd></div>
          <div><dt>Preferred contact</dt><dd>{customer.preferredCommunicationMethod ?? 'Not set'}</dd></div>
          <div><dt>Language</dt><dd>{customer.preferredLanguage ?? 'Not set'}</dd></div>
        </dl>
      </section>
      <section className="crm-overview-card">
        <p className="eyebrow">Relationship snapshot</p>
        <div className="crm-mini-metrics">
          <div><strong>{profile.contacts.length}</strong><span>Contacts</span></div>
          <div><strong>{profile.sites.length}</strong><span>Sites</span></div>
          <div><strong>{profile.history.length}</strong><span>Requests</span></div>
          <div><strong>{profile.complaints.filter((item) => item.status < 4 || item.status === 6).length}</strong><span>Open complaints</span></div>
        </div>
        <p className="crm-subheading">Customer segments</p>
        <div className="crm-tags">{profile.tags.map((tag) => <span key={tag.id}>{tag.name}<button type="button" onClick={() => onRemoveTag(tag.id)} aria-label={`Remove ${tag.name}`}>×</button></span>)}</div>
        <form className="crm-inline-form" onSubmit={(event) => { event.preventDefault(); if (tagName.trim()) { onAddTag(tagName.trim()); setTagName('') } }}>
          <input aria-label="Add segment tag" value={tagName} onChange={(event) => setTagName(event.target.value)} placeholder="Add a customer tag" maxLength={50} />
          <button type="submit" className="secondary-button">Add tag</button>
        </form>
      </section>
      <section className="crm-overview-card">
        <p className="eyebrow">Customer portal access</p>
        {profile.portalAccess.length === 0
          ? <p className="crm-portal-empty">No portal accounts are linked to this customer.</p>
          : <div className="crm-portal-access">{profile.portalAccess.map((access) =>
            <div key={access.userId}><strong>{access.name}</strong><span>{access.email}</span></div>)}</div>}
        <small className="crm-portal-help">Portal access is granted only through an explicit customer membership.</small>
      </section>
    </div>
  )
}

function ContactsPanel({ customerId, contacts, api, runMutation }: {
  customerId: string; contacts: Contact[]; api: <T,>(path: string, init?: RequestInit) => Promise<T>
  runMutation: (action: () => Promise<unknown>, message: string) => Promise<void>
}) {
  const [firstName, setFirstName] = useState('')
  const [lastName, setLastName] = useState('')
  const [email, setEmail] = useState('')
  const [phone, setPhone] = useState('')
  const [role, setRole] = useState('General Contact')
  const [jobTitle, setJobTitle] = useState('')
  const [primary, setPrimary] = useState(false)
  const [channel, setChannel] = useState('Email')
  function submit(event: FormEvent) {
    event.preventDefault()
    void runMutation(() => api(`/api/customers/${customerId}/contacts`, {
      method: 'POST', body: JSON.stringify({
        firstName, lastName, email: email || null, phone: phone || null,
        role, jobTitle: jobTitle || null, department: null, alternativePhone: null,
        isPrimary: primary, preferredCommunicationMethod: channel,
      }),
    }), 'Customer contact added.')
    setFirstName(''); setLastName(''); setEmail(''); setPhone(''); setJobTitle('')
  }
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Customer contacts</h4><p>People linked to this customer. Portal access is assigned separately.</p></div><span>{contacts.length} contacts</span></div>
    <div className="crm-card-grid">{contacts.map((contact) => <article className="crm-record-card" key={contact.id}>
      <div className="crm-record-top"><strong>{contact.firstName} {contact.lastName}</strong>{contact.isPrimary && <span className="crm-pill">Primary</span>}</div>
      <span>{contact.role}{contact.jobTitle ? ` · ${contact.jobTitle}` : ''}</span>
      <small>{contact.email ?? 'No email'}{contact.phone ? ` · ${contact.phone}` : ''}</small>
      <small>Prefers {contact.preferredCommunicationMethod}</small>
    </article>)}</div>
    <form className="crm-form-grid" onSubmit={submit}>
      <label>First name<input value={firstName} onChange={(event) => setFirstName(event.target.value)} required maxLength={100} /></label>
      <label>Last name<input value={lastName} onChange={(event) => setLastName(event.target.value)} maxLength={100} /></label>
      <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} maxLength={320} /></label>
      <label>Phone<input value={phone} onChange={(event) => setPhone(event.target.value)} maxLength={50} /></label>
      <label>Contact role<select value={role} onChange={(event) => setRole(event.target.value)}><option>General Contact</option><option>Technical Contact</option><option>Billing Contact</option><option>Decision Maker</option><option>Service Approver</option></select></label>
      <label>Job title<input value={jobTitle} onChange={(event) => setJobTitle(event.target.value)} maxLength={100} /></label>
      <label>Preferred channel<select value={channel} onChange={(event) => setChannel(event.target.value)}><option>Email</option><option>Phone</option><option>SMS</option><option>WhatsApp</option><option>In-App Message</option></select></label>
      <label className="crm-check"><input type="checkbox" checked={primary} onChange={(event) => setPrimary(event.target.checked)} /> Primary contact</label>
      <button type="submit" className="primary-button">Add contact</button>
    </form>
  </div>
}

function SitesPanel({ customerId, sites, api, runMutation }: {
  customerId: string; sites: Site[]; api: <T,>(path: string, init?: RequestInit) => Promise<T>
  runMutation: (action: () => Promise<unknown>, message: string) => Promise<void>
}) {
  const [name, setName] = useState('')
  const [code, setCode] = useState('')
  const [address, setAddress] = useState('')
  const [city, setCity] = useState('')
  const [country, setCountry] = useState('')
  const [contact, setContact] = useState('')
  const [instructions, setInstructions] = useState('')
  function submit(event: FormEvent) {
    event.preventDefault()
    void runMutation(() => api(`/api/customers/${customerId}/sites`, {
      method: 'POST', body: JSON.stringify({
        name, code: code || null, address, city, country,
        contactPerson: contact || null, contactNumber: null,
        latitude: null, longitude: null, operatingHours: null,
        accessInstructions: instructions || null, specialRequirements: null,
      }),
    }), 'Customer site added.')
    setName(''); setCode(''); setAddress(''); setCity(''); setCountry(''); setContact(''); setInstructions('')
  }
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Service locations</h4><p>Each site can have local access instructions and service contacts.</p></div><span>{sites.length} active sites</span></div>
    <div className="crm-card-grid">{sites.map((site) => <article className="crm-record-card" key={site.id}>
      <div className="crm-record-top"><strong>{site.name}</strong>{site.code && <span className="crm-pill">{site.code}</span>}</div>
      <span>{site.address}</span><small>{site.city}, {site.country}</small>
      {site.contactPerson && <small>Contact: {site.contactPerson}{site.contactNumber ? ` · ${site.contactNumber}` : ''}</small>}
      {site.accessInstructions && <small>Access: {site.accessInstructions}</small>}
    </article>)}</div>
    <form className="crm-form-grid" onSubmit={submit}>
      <label>Site name<input value={name} onChange={(event) => setName(event.target.value)} required maxLength={150} /></label>
      <label>Site code<input value={code} onChange={(event) => setCode(event.target.value)} maxLength={50} /></label>
      <label>Address<input value={address} onChange={(event) => setAddress(event.target.value)} required maxLength={500} /></label>
      <label>City<input value={city} onChange={(event) => setCity(event.target.value)} required maxLength={100} /></label>
      <label>Country<input value={country} onChange={(event) => setCountry(event.target.value)} required maxLength={100} /></label>
      <label>Site contact<input value={contact} onChange={(event) => setContact(event.target.value)} maxLength={200} /></label>
      <label className="crm-span-two">Access instructions<input value={instructions} onChange={(event) => setInstructions(event.target.value)} maxLength={1000} /></label>
      <button type="submit" className="primary-button">Add site</button>
    </form>
  </div>
}

function HistoryPanel({ history }: { history: HistoryItem[] }) {
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Service history</h4><p>Requests are sourced from the service desk and are not duplicated in CRM.</p></div><span>{history.length} requests</span></div>
    {history.length === 0 ? <EmptyState title="No service history yet" detail="Requests for this customer will appear here." /> :
      <div className="crm-history-list">{history.map((item) => <article key={item.id}>
        <div><span className="crm-history-date">{dateLabel(item.createdAt)}</span><strong>{item.title}</strong><small>{item.reference} · {item.category}</small></div>
          <span className={`crm-status crm-request-status-${item.status}`}>{requestStatus(item.status)} · {requestPriority(item.priority)}</span>
        {item.resolutionSummary && <p>{item.resolutionSummary}</p>}
      </article>)}</div>}
  </div>
}

function ComplaintsPanel({ customerId, complaints, history, api, runMutation }: {
  customerId: string; complaints: Complaint[]; history: HistoryItem[]
  api: <T,>(path: string, init?: RequestInit) => Promise<T>
  runMutation: (action: () => Promise<unknown>, message: string) => Promise<void>
}) {
  const [category, setCategory] = useState('Service Quality')
  const [description, setDescription] = useState('')
  const [requestId, setRequestId] = useState('')
  const [priority, setPriority] = useState(1)
  const [resolution, setResolution] = useState('')
  const categories = ['Service Quality', 'Technician Behaviour', 'Delayed Service', 'Billing Dispute', 'Communication Problem', 'Equipment Issue', 'Other']
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Complaints and follow-up</h4><p>Track ownership, investigation, resolution and reopening.</p></div><span>{complaints.filter((item) => item.status < 4 || item.status === 6).length} open</span></div>
    <div className="crm-card-grid">{complaints.map((item) => <article className="crm-record-card" key={item.id}>
      <div className="crm-record-top"><strong>{item.reference} · {item.category}</strong><span className={`crm-status crm-complaint-status-${item.status}`}>{complaintStatus(item.status)}</span></div>
      <p>{item.description}</p><small>{complaintPriority(item.priority)} priority · {dateLabel(item.createdAt)}</small>
      {item.resolution && <small>Resolution: {item.resolution}</small>}
      {item.status !== 5 && <form className="crm-status-form" onSubmit={(event) => {
        event.preventDefault()
        const nextStatus = item.status === 0 ? 1 : item.status === 1 ? 3 : item.status === 2 ? 3 : item.status === 3 ? 4 : item.status === 6 ? 1 : 5
        void runMutation(() => api(`/api/customers/${customerId}/complaints/${item.id}/status`, {
          method: 'PATCH', body: JSON.stringify({
            status: nextStatus, resolution: nextStatus === 4 ? resolution : null,
            note: null, assignedUserId: null,
          }),
        }), `Complaint moved to ${complaintStatus(nextStatus).toLowerCase()}.`)
      }}>
        {item.status === 3 && <input aria-label="Complaint resolution" value={resolution} onChange={(event) => setResolution(event.target.value)} placeholder="Resolution required" required maxLength={4000} />}
        <button type="submit" className="secondary-button">{item.status === 3 ? 'Resolve' : item.status === 4 ? 'Close complaint' : item.status === 6 ? 'Reopen complaint' : 'Advance complaint'}</button>
      </form>}
    </article>)}</div>
    <form className="crm-form-grid" onSubmit={(event) => {
      event.preventDefault()
      void runMutation(() => api(`/api/customers/${customerId}/complaints`, {
        method: 'POST',
        body: JSON.stringify({ category, description, priority, serviceRequestId: requestId || null }),
      }), 'Complaint registered.')
      setDescription(''); setRequestId('')
    }}>
      <label>Category<select value={category} onChange={(event) => setCategory(event.target.value)}>{categories.map((name) => <option key={name}>{name}</option>)}</select></label>
      <label>Priority<select value={priority} onChange={(event) => setPriority(Number(event.target.value))}><option value={0}>Low</option><option value={1}>Medium</option><option value={2}>High</option></select></label>
      <label>Related request<select value={requestId} onChange={(event) => setRequestId(event.target.value)}><option value="">No linked request</option>{history.map((request) => <option key={request.id} value={request.id}>{request.reference} · {request.title}</option>)}</select></label>
      <label className="crm-span-two">Complaint description<textarea value={description} onChange={(event) => setDescription(event.target.value)} required minLength={2} maxLength={4000} /></label>
      <button type="submit" className="primary-button">Register complaint</button>
    </form>
  </div>
}

function CommunicationsPanel({ customerId, items, contacts, history, api, runMutation }: {
  customerId: string; items: Interaction[]; contacts: Contact[]; history: HistoryItem[]
  api: <T,>(path: string, init?: RequestInit) => Promise<T>
  runMutation: (action: () => Promise<unknown>, message: string) => Promise<void>
}) {
  const [channel, setChannel] = useState('Phone Call')
  const [subject, setSubject] = useState('')
  const [summary, setSummary] = useState('')
  const [outcome, setOutcome] = useState('')
  const [contactId, setContactId] = useState('')
  const [serviceRequestId, setServiceRequestId] = useState('')
  const [followUpAt, setFollowUpAt] = useState('')
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Customer communications</h4><p>Log calls, email, meetings and follow-ups for the relationship timeline.</p></div><span>{items.length} interactions</span></div>
    {items.length === 0 ? <EmptyState title="No communication history" detail="Add an interaction to keep important conversations in one place." /> :
      <div className="crm-history-list">{items.map((item) => <article key={item.id}>
        <div><span className="crm-history-date">{dateLabel(item.occurredAt)} · {item.channel}</span><strong>{item.subject}</strong><small>{item.summary}</small></div>
        {item.outcome && <p>{item.outcome}</p>}
        {item.followUpAt && <span className="crm-pill">Follow up {dateLabel(item.followUpAt)}</span>}
      </article>)}</div>}
    <form className="crm-form-grid" onSubmit={(event) => {
      event.preventDefault()
      void runMutation(() => api(`/api/customers/${customerId}/interactions`, {
        method: 'POST',
        body: JSON.stringify({
          channel, subject, summary, outcome: outcome || null,
          occurredAt: new Date().toISOString(), followUpAt: followUpAt ? new Date(followUpAt).toISOString() : null,
          contactId: contactId || null, serviceRequestId: serviceRequestId || null,
        }),
      }), 'Communication recorded.')
      setSubject(''); setSummary(''); setOutcome(''); setFollowUpAt('')
    }}>
      <label>Channel<select value={channel} onChange={(event) => setChannel(event.target.value)}><option>Phone Call</option><option>Email</option><option>In-App Message</option><option>SMS</option><option>WhatsApp</option><option>Meeting</option></select></label>
      <label>Contact<select value={contactId} onChange={(event) => setContactId(event.target.value)}><option value="">General customer interaction</option>{contacts.map((contact) => <option key={contact.id} value={contact.id}>{contact.firstName} {contact.lastName}</option>)}</select></label>
      <label>Related request<select value={serviceRequestId} onChange={(event) => setServiceRequestId(event.target.value)}><option value="">No linked request</option>{history.map((request) => <option key={request.id} value={request.id}>{request.reference}</option>)}</select></label>
      <label>Follow-up date<input type="date" value={followUpAt} onChange={(event) => setFollowUpAt(event.target.value)} /></label>
      <label className="crm-span-two">Subject<input value={subject} onChange={(event) => setSubject(event.target.value)} required maxLength={200} /></label>
      <label className="crm-span-two">Summary<textarea value={summary} onChange={(event) => setSummary(event.target.value)} required minLength={2} maxLength={4000} /></label>
      <label className="crm-span-two">Outcome<input value={outcome} onChange={(event) => setOutcome(event.target.value)} maxLength={1000} /></label>
      <button type="submit" className="primary-button">Record communication</button>
    </form>
  </div>
}

function NotesPanel({ customerId, items, contacts, sites, api, runMutation }: {
  customerId: string; items: Note[]; contacts: Contact[]; sites: Site[]
  api: <T,>(path: string, init?: RequestInit) => Promise<T>
  runMutation: (action: () => Promise<unknown>, message: string) => Promise<void>
}) {
  const [body, setBody] = useState('')
  const [visibility, setVisibility] = useState(0)
  const [contactId, setContactId] = useState('')
  const [siteId, setSiteId] = useState('')
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Customer notes</h4><p>Internal notes remain private; customer-visible notes are exposed only through the scoped portal endpoint.</p></div><span>{items.length} notes</span></div>
    {items.map((item) => <article className="crm-note" key={item.id}>
      <div><span className={`crm-pill ${item.visibility === 0 ? 'crm-pill-internal' : ''}`}>{item.visibility === 0 ? 'Internal' : 'Customer visible'}</span><small>{dateLabel(item.createdAt)}</small></div>
      <p>{item.body}</p>
    </article>)}
    {items.length === 0 && <EmptyState title="No customer notes" detail="Record preferences, access requirements or follow-up context." />}
    <form className="crm-form-grid" onSubmit={(event) => {
      event.preventDefault()
      void runMutation(() => api(`/api/customers/${customerId}/notes`, {
        method: 'POST',
        body: JSON.stringify({ body, visibility, contactId: contactId || null, siteId: siteId || null }),
      }), 'Customer note saved.')
      setBody('')
    }}>
      <label>Visibility<select value={visibility} onChange={(event) => setVisibility(Number(event.target.value))}><option value={0}>Internal only</option><option value={1}>Customer visible</option></select></label>
      <label>Contact<select value={contactId} onChange={(event) => setContactId(event.target.value)}><option value="">General note</option>{contacts.map((contact) => <option key={contact.id} value={contact.id}>{contact.firstName} {contact.lastName}</option>)}</select></label>
      <label>Site<select value={siteId} onChange={(event) => setSiteId(event.target.value)}><option value="">All sites</option>{sites.map((site) => <option key={site.id} value={site.id}>{site.name}</option>)}</select></label>
      <label className="crm-span-two">Note<textarea value={body} onChange={(event) => setBody(event.target.value)} required minLength={2} maxLength={4000} /></label>
      <button type="submit" className="primary-button">Save note</button>
    </form>
  </div>
}

function FeedbackPanel({ items }: { items: Feedback[] }) {
  const average = items.length ? items.reduce((sum, item) => sum + item.rating, 0) / items.length : 0
  const npsItems = items.filter((item) => item.netPromoterScore !== null)
  const promoters = npsItems.filter((item) => item.netPromoterScore! >= 9).length
  const detractors = npsItems.filter((item) => item.netPromoterScore! <= 6).length
  const nps = npsItems.length ? Math.round((promoters - detractors) * 100 / npsItems.length) : null
  return <div className="crm-panel-content">
    <div className="crm-section-heading"><div><h4>Customer satisfaction</h4><p>Feedback is linked to completed service requests.</p></div><span>{items.length} responses</span></div>
    <div className="crm-feedback-metrics">
      <article><span>Average rating</span><strong>{items.length ? `${average.toFixed(1)} / 5` : '—'}</strong></article>
      <article><span>CSAT</span><strong>{items.length ? `${Math.round(items.filter((item) => item.rating >= 4).length * 100 / items.length)}%` : '—'}</strong></article>
      <article><span>NPS</span><strong>{nps === null ? '—' : nps}</strong></article>
    </div>
    {items.length === 0 ? <EmptyState title="No feedback received" detail="Customers can rate completed requests from their portal." /> :
      <div className="crm-history-list">{items.map((item) => <article key={item.id}>
        <div><span className="crm-history-date">{dateLabel(item.createdAt)} · {item.rating}/5 stars</span>
          <strong>{item.netPromoterScore === null ? 'Satisfaction response' : `Recommendation score ${item.netPromoterScore}/10`}</strong>
          <small>{item.comment ?? 'No comment provided'}</small></div>
        <span className="crm-pill">Service request</span>
      </article>)}</div>}
  </div>
}

function CustomerEditor({ initial, onCancel, onSave }: {
  initial: Customer | null; onCancel: () => void; onSave: (input: CustomerInput) => Promise<Customer>
}) {
  const [name, setName] = useState(initial?.name ?? '')
  const [type, setType] = useState(initial?.type ?? 1)
  const [email, setEmail] = useState(initial?.email ?? '')
  const [phone, setPhone] = useState(initial?.phone ?? '')
  const [industry, setIndustry] = useState(initial?.industry ?? '')
  const [address, setAddress] = useState(initial?.address ?? '')
  const [billingAddress, setBillingAddress] = useState(initial?.billingAddress ?? '')
  const [language, setLanguage] = useState(initial?.preferredLanguage ?? '')
  const [channel, setChannel] = useState(initial?.preferredCommunicationMethod ?? '')
  const [duplicates, setDuplicates] = useState<Duplicate[]>([])
  const [confirmDuplicates, setConfirmDuplicates] = useState(false)
  const [error, setError] = useState('')
  const [saving, setSaving] = useState(false)

  async function submit(event: FormEvent) {
    event.preventDefault()
    setSaving(true); setError('')
    try {
      await onSave({
        name, type, email: email || null, phone: phone || null, address,
        billingAddress: billingAddress || null, industry: industry || null,
        preferredLanguage: language || null, preferredCommunicationMethod: channel || null,
        confirmPotentialDuplicate: confirmDuplicates,
      })
    } catch (reason) {
      if (reason instanceof CustomerApiError && reason.status === 409 && reason.payload.duplicates) {
        setDuplicates(reason.payload.duplicates)
        setConfirmDuplicates(false)
      } else {
        setError(reason instanceof Error ? reason.message : 'Could not save this customer.')
      }
    } finally {
      setSaving(false)
    }
  }

  return <div className="crm-modal-backdrop" onMouseDown={onCancel}>
    <form className="crm-editor" onSubmit={submit} onMouseDown={(event) => event.stopPropagation()}>
      <div className="crm-modal-heading"><div><p className="eyebrow">Customer profile</p><h3>{initial ? 'Edit customer' : 'Add customer'}</h3></div><button type="button" aria-label="Close" onClick={onCancel}>×</button></div>
      <div className="crm-form-grid">
        <label>Customer name<input value={name} onChange={(event) => setName(event.target.value)} required autoFocus maxLength={200} /></label>
        <label>Customer type<select value={type} onChange={(event) => setType(Number(event.target.value))}><option value={0}>Individual</option><option value={1}>Corporate</option></select></label>
        <label>Email<input type="email" value={email} onChange={(event) => setEmail(event.target.value)} maxLength={320} /></label>
        <label>Phone<input value={phone} onChange={(event) => setPhone(event.target.value)} maxLength={50} /></label>
        <label>Industry<input value={industry} onChange={(event) => setIndustry(event.target.value)} maxLength={100} /></label>
        <label>Preferred language<input value={language} onChange={(event) => setLanguage(event.target.value)} maxLength={80} /></label>
        <label>Preferred channel<select value={channel} onChange={(event) => setChannel(event.target.value)}><option value="">Not set</option><option>Email</option><option>Phone</option><option>SMS</option><option>WhatsApp</option></select></label>
        <label className="crm-span-two">Service address<input value={address} onChange={(event) => setAddress(event.target.value)} maxLength={500} /></label>
        <label className="crm-span-two">Billing address<input value={billingAddress} onChange={(event) => setBillingAddress(event.target.value)} maxLength={500} placeholder="Leave blank to use service address" /></label>
      </div>
      {duplicates.length > 0 && <div className="crm-duplicate-warning" role="alert">
        <strong>Possible existing customer</strong><span>Review these matches before confirming creation.</span>
        {duplicates.map((item) => <small key={item.id}>{item.name} · {item.reference}{item.email ? ` · ${item.email}` : ''}</small>)}
        <label className="crm-check"><input type="checkbox" checked={confirmDuplicates} onChange={(event) => setConfirmDuplicates(event.target.checked)} /> I reviewed the matches and want to continue</label>
      </div>}
      {error && <p className="form-error">{error}</p>}
      <div className="dialog-actions"><button type="button" className="secondary-button" onClick={onCancel}>Cancel</button><button type="submit" className="primary-button" disabled={saving || (duplicates.length > 0 && !confirmDuplicates)}>{saving ? 'Saving…' : initial ? 'Save changes' : 'Create customer'}</button></div>
    </form>
  </div>
}

function CustomerImportDialog({ token, onClose, onImported }: {
  token: string; onClose: () => void; onImported: () => Promise<void>
}) {
  const [file, setFile] = useState<File | null>(null)
  const [rows, setRows] = useState<{ row: number; name: string; accepted: boolean; message: string | null }[]>([])
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)
  const [previewed, setPreviewed] = useState(false)
  const [summary, setSummary] = useState('')

  async function upload(preview: boolean) {
    if (!file) return
    setBusy(true); setError('')
    try {
      const form = new FormData()
      form.append('file', file)
      const response = await fetch(`${apiUrl}/api/customers/import?preview=${preview}`, {
        method: 'POST', headers: { Authorization: `Bearer ${token}` }, body: form,
      })
      const result = await response.json().catch(() => ({})) as {
        message?: string; rows?: typeof rows; importedRows?: number; rejectedRows?: number
      }
      if (!response.ok)
        throw new Error(result.message ?? `Import failed (HTTP ${response.status}).`)
      if (preview) {
        setRows(result.rows ?? [])
        setPreviewed(true)
      } else {
        setSummary(`${result.importedRows ?? 0} imported · ${result.rejectedRows ?? 0} skipped`)
        await onImported()
      }
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not process this import.')
    } finally {
      setBusy(false)
    }
  }

  return <div className="crm-modal-backdrop" onMouseDown={onClose}>
    <section className="crm-editor crm-import-dialog" onMouseDown={(event) => event.stopPropagation()}>
      <div className="crm-modal-heading"><div><p className="eyebrow">Customer data</p><h3>Import from CSV</h3></div><button type="button" aria-label="Close" onClick={onClose}>×</button></div>
      <p className="crm-help">Upload a CSV with a <strong>Name</strong> column. Optional columns: Type, Email, Phone, Industry, Address, BillingAddress. Imports are limited to 500 rows and 2 MB.</p>
      <label className="crm-file-input">CSV file<input type="file" accept=".csv,text/csv" onChange={(event) => { setFile(event.target.files?.[0] ?? null); setPreviewed(false); setRows([]); setSummary('') }} /></label>
      {previewed && <div className="crm-import-results">
        <strong>Preview — {rows.filter((item) => item.accepted).length} ready, {rows.filter((item) => !item.accepted).length} need review</strong>
        {rows.map((row) => <div className={row.accepted ? 'valid' : 'invalid'} key={row.row}><span>Row {row.row}: {row.name || '(unnamed)'}</span><small>{row.message ?? 'Ready to import'}</small></div>)}
      </div>}
      {summary && <p className="crm-success">{summary}</p>}
      {error && <p className="form-error">{error}</p>}
      <div className="dialog-actions">
        <button type="button" className="secondary-button" onClick={onClose}>Close</button>
        {!previewed && <button type="button" className="primary-button" disabled={!file || busy} onClick={() => void upload(true)}>{busy ? 'Checking…' : 'Preview import'}</button>}
        {previewed && !summary && <button type="button" className="primary-button" disabled={busy || rows.every((item) => !item.accepted)} onClick={() => void upload(false)}>{busy ? 'Importing…' : 'Confirm import'}</button>}
      </div>
    </section>
  </div>
}

function EmptyState({ title, detail }: { title: string; detail: string }) {
  return <div className="crm-empty"><strong>{title}</strong><span>{detail}</span></div>
}

export { CustomerCrm }
