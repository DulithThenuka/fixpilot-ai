import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'
import { AccountAccessControl } from './AccountAccessControl'
import './OrganizationAdmin.css'

type Profile = {
  id: string
  name: string
  slug: string
  businessType: string
  contactEmail: string
  phone: string
  address: string
  timeZoneId: string
  status: string
  createdAt: string
}

type Branch = {
  id: string
  name: string
  code: string
  address: string
  phone: string
  isActive: boolean
}

type Member = {
  id: string
  name: string
  email: string
  role: string
  customRoleName: string | null
  customRoleId: string | null
  status: string
  isAllBranches: boolean
  branchIds: string[]
}

type Invitation = {
  id: string
  email: string
  role: string
  status: string
  expiresAt: string
  branchIds: string[]
}

type ServiceCategory = {
  id: string
  name: string
  description: string
  isActive: boolean
  sortOrder: number
}

type BusinessHour = {
  dayOfWeek: number
  opensAt: string
  closesAt: string
  isClosed: boolean
}

type Holiday = { id: string; date: string; name: string }
type CustomRole = {
  id: string
  name: string
  baseRole: string
  isActive: boolean
  permissions: string[]
}
type Dashboard = {
  totalRequests: number
  openRequests: number
  activeMembers: number
  pendingInvitations: number
  activeBranches: number
  activeCategories: number
  upcomingHolidays: number
}

const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'
const dayNames = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
const tabs = ['Overview', 'Profile', 'Branches', 'Team & invitations', 'Roles & permissions', 'Business hours', 'Holidays', 'Categories', 'Lifecycle']

export function OrganizationAdmin({ token, onProfileChanged }: {
  token: string
  onProfileChanged: (profile: Profile) => void
}) {
  const [tab, setTab] = useState('Overview')
  const [profile, setProfile] = useState<Profile | null>(null)
  const [dashboard, setDashboard] = useState<Dashboard | null>(null)
  const [branches, setBranches] = useState<Branch[]>([])
  const [members, setMembers] = useState<Member[]>([])
  const [customRoles, setCustomRoles] = useState<CustomRole[]>([])
  const [invitations, setInvitations] = useState<Invitation[]>([])
  const [categories, setCategories] = useState<ServiceCategory[]>([])
  const [hours, setHours] = useState<BusinessHour[]>([])
  const [holidays, setHolidays] = useState<Holiday[]>([])
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [newInviteUrl, setNewInviteUrl] = useState('')
  const [loading, setLoading] = useState(true)

  const request = useCallback(async <T,>(path: string, init?: RequestInit): Promise<T> => {
    const response = await fetch(`${apiUrl}${path}`, {
      ...init,
      headers: {
        Authorization: `Bearer ${token}`,
        'Content-Type': 'application/json',
        ...init?.headers,
      },
    })
    if (!response.ok) {
      const body = await response.json().catch(() => null)
      throw new Error(body?.message ?? `Request failed (${response.status}).`)
    }
    if (response.status === 204)
      return undefined as T
    return response.json() as Promise<T>
  }, [token])

  const load = useCallback(async () => {
    try {
      const nextProfile = await request<Profile>('/api/organization/profile')
      setProfile(nextProfile)
      if (nextProfile.status !== 'Active') {
        setError('')
        setTab('Lifecycle')
        return
      }

      const [nextDashboard, nextBranches, nextHours, nextHolidays, nextCategories, nextMembers, nextInvitations, nextCustomRoles] =
        await Promise.all([
          request<Dashboard>('/api/organization/dashboard'),
          request<Branch[]>('/api/branches'),
          request<BusinessHour[]>('/api/organization/business-hours'),
          request<Holiday[]>('/api/organization/holidays'),
          request<ServiceCategory[]>('/api/organization/categories'),
          request<Member[]>('/api/organization/members'),
          request<Invitation[]>('/api/organization/invitations'),
          request<CustomRole[]>('/api/permissions/custom-roles'),
        ])
      setError('')
      setDashboard(nextDashboard)
      setBranches(nextBranches)
      setHours(nextHours)
      setHolidays(nextHolidays)
      setCategories(nextCategories)
      setMembers(nextMembers)
      setInvitations(nextInvitations)
      setCustomRoles(nextCustomRoles)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load organization settings.')
    } finally {
      setLoading(false)
    }
  }, [request])

  useEffect(() => { void load() }, [load])

  async function submit(
    event: FormEvent,
    action: () => Promise<void>,
    message: string,
  ) {
    event.preventDefault()
    setError('')
    try {
      await action()
      setNotice(message)
      await load()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'The request could not be completed.')
    }
  }

  async function saveProfile(event: FormEvent) {
    if (!profile) return
    await submit(event, async () => {
      const updated = await request<Profile>('/api/organization/profile', {
        method: 'PUT',
        body: JSON.stringify({ ...profile, contactEmail: profile.contactEmail || null }),
      })
      setProfile(updated)
      onProfileChanged(updated)
    }, 'Organization profile saved.')
  }

  async function createBranch(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request<Branch>('/api/branches', {
        method: 'POST',
        body: JSON.stringify({
          name: formValue(form, 'name'),
          code: formValue(form, 'code'),
          address: formValue(form, 'address'),
          phone: formValue(form, 'phone'),
        }),
      })
      form.reset()
    }, 'Branch created.')
  }

  async function updateMember(event: FormEvent<HTMLFormElement>, member: Member) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request<Member>(`/api/organization/members/${member.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          role: formValue(form, 'role'),
          status: formValue(form, 'status'),
          isAllBranches: formValue(form, 'isAllBranches') === 'all',
          branchIds: form.getAll('branchIds').map(String),
          customRoleId: formValue(form, 'customRoleId') || null,
        }),
      })
    }, 'Membership updated.')
  }

  async function createInvitation(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      const invitation = await request<{ acceptUrl: string }>('/api/organization/invitations', {
        method: 'POST',
        body: JSON.stringify({
          email: formValue(form, 'email'),
          role: formValue(form, 'role'),
          branchIds: formValue(form, 'allBranches') === 'on'
            ? []
            : form.getAll('branchIds').map(String),
        }),
      })
      setNewInviteUrl(invitation.acceptUrl)
      form.reset()
    }, 'Invitation created.')
  }

  async function saveHours(event: FormEvent) {
    await submit(event, async () => {
      const updated = await request<BusinessHour[]>('/api/organization/business-hours', {
        method: 'PUT',
        body: JSON.stringify(hours),
      })
      setHours(updated)
    }, 'Business hours saved.')
  }

  async function addHoliday(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request<Holiday>('/api/organization/holidays', {
        method: 'POST',
        body: JSON.stringify({
          date: formValue(form, 'date'),
          name: formValue(form, 'name'),
        }),
      })
      form.reset()
    }, 'Holiday added.')
  }

  async function addCategory(event: FormEvent<HTMLFormElement>) {
    const form = event.currentTarget
    await submit(event, async () => {
      await request<ServiceCategory>('/api/organization/categories', {
        method: 'POST',
        body: JSON.stringify({
          name: formValue(form, 'name'),
          description: formValue(form, 'description'),
          sortOrder: categories.length,
        }),
      })
      form.reset()
    }, 'Service category added.')
  }

  async function toggleCategory(category: ServiceCategory) {
    try {
      await request<ServiceCategory>(`/api/organization/categories/${category.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          name: category.name,
          description: category.description,
          isActive: !category.isActive,
          sortOrder: category.sortOrder,
        }),
      })
      await load()
      setNotice(`Category ${category.isActive ? 'deactivated' : 'activated'}.`)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update category.')
    }
  }

  async function updateLifecycle(status: string) {
    if (!window.confirm(`Change this organization to ${status.toLowerCase()}?`)) return
    try {
      const updated = await request<Profile>('/api/organization/lifecycle', {
        method: 'PUT',
        body: JSON.stringify({ status }),
      })
      setProfile(updated)
      onProfileChanged(updated)
      setNotice(`Organization status changed to ${status}.`)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update organization status.')
    }
  }

  async function deactivateBranch(branch: Branch) {
    if (!window.confirm(`Deactivate ${branch.name}?`)) return
    try {
      await request<void>(`/api/branches/${branch.id}`, { method: 'DELETE' })
      await load()
      setNotice('Branch deactivated.')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not deactivate branch.')
    }
  }

  async function deleteHoliday(holiday: Holiday) {
    try {
      await request<void>(`/api/organization/holidays/${holiday.id}`, { method: 'DELETE' })
      await load()
      setNotice('Holiday removed.')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not remove holiday.')
    }
  }

  async function revokeInvitation(invitation: Invitation) {
    try {
      await request<void>(`/api/organization/invitations/${invitation.id}`, { method: 'DELETE' })
      await load()
      setNotice('Invitation revoked.')
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not revoke invitation.')
    }
  }

  return (
    <section className="org-admin">
      {dashboard && (
        <div className="org-metrics">
          {[
            ['Open requests', dashboard.openRequests],
            ['Active members', dashboard.activeMembers],
            ['Branches', dashboard.activeBranches],
            ['Pending invites', dashboard.pendingInvitations],
            ['Categories', dashboard.activeCategories],
            ['Upcoming holidays', dashboard.upcomingHolidays],
          ].map(([label, value]) => <article key={String(label)}><span>{String(label)}</span><strong>{String(value)}</strong></article>)}
        </div>
      )}
      <nav className="org-tabs" aria-label="Organization management">
        {tabs.map((item) => <button
          type="button"
          className={tab === item ? 'active' : ''}
          key={item}
          onClick={() => setTab(item)}
        >{item}</button>)}
      </nav>
      {notice && <p className="org-notice" role="status">{notice}<button type="button" onClick={() => setNotice('')}>Dismiss</button></p>}
      {error && <p className="org-error" role="alert">{error}</p>}
      {newInviteUrl && <p className="org-invite-link" role="status">
        Share this invitation: <a href={newInviteUrl}>{newInviteUrl}</a>
        <button type="button" onClick={() => {
          void navigator.clipboard.writeText(newInviteUrl)
            .then(() => setNotice('Invitation link copied.'))
            .catch(() => setError('Could not copy the invitation link; copy it directly from the link above.'))
        }}>Copy link</button>
      </p>}
      {loading && <p className="org-loading">Loading organization settings…</p>}
      {!loading && profile && (
        <>
          {tab === 'Overview' && <Overview profile={profile} dashboard={dashboard} members={members} branches={branches} />}
          {tab === 'Profile' && <ProfileForm profile={profile} onChange={setProfile} onSubmit={saveProfile} />}
          {tab === 'Branches' && <BranchesPanel branches={branches} onCreate={createBranch} onDeactivate={deactivateBranch} />}
          {tab === 'Team & invitations' && <TeamPanel
            members={members}
            invitations={invitations}
            customRoles={customRoles}
            branches={branches.filter((branch) => branch.isActive)}
            onUpdate={updateMember}
            onInvite={createInvitation}
            onRevoke={revokeInvitation}
          />}
          {tab === 'Roles & permissions' && <AccountAccessControl
            token={token}
            onRolesChanged={load}
          />}
          {tab === 'Business hours' && <HoursPanel hours={hours} onChange={setHours} onSubmit={saveHours} />}
          {tab === 'Holidays' && <HolidaysPanel holidays={holidays} onAdd={addHoliday} onDelete={deleteHoliday} />}
          {tab === 'Categories' && <CategoriesPanel categories={categories} onAdd={addCategory} onToggle={toggleCategory} />}
          {tab === 'Lifecycle' && <LifecyclePanel profile={profile} onChange={updateLifecycle} />}
        </>
      )}
    </section>
  )
}

function Overview({ profile, dashboard, members, branches }: {
  profile: Profile
  dashboard: Dashboard | null
  members: Member[]
  branches: Branch[]
}) {
  return (
    <div className="org-panel-grid">
      <article className="org-card"><p className="eyebrow">Active workspace</p><h3>{profile.name}</h3>
        <p>{profile.slug} · {profile.status}</p><p>{profile.businessType || 'Business type not set'}</p>
        <p>{profile.address || 'Business address not set'}</p>
      </article>
      <article className="org-card"><p className="eyebrow">Organization setup</p>
        <p>{branches.filter((branch) => branch.isActive).length} active branches</p>
        <p>{members.filter((member) => member.status === 'Active').length} active members</p>
        <p>{dashboard?.pendingInvitations ?? 0} pending invitations</p>
      </article>
    </div>
  )
}

function ProfileForm({ profile, onChange, onSubmit }: {
  profile: Profile
  onChange: (profile: Profile) => void
  onSubmit: (event: FormEvent) => Promise<void>
}) {
  return (
    <form className="org-card org-form" onSubmit={onSubmit}>
      <div><p className="eyebrow">Organization details</p><h3>Workspace profile</h3></div>
      <label>Organization name<input required minLength={2} maxLength={200} value={profile.name} onChange={(event) => onChange({ ...profile, name: event.target.value })} /></label>
      <label>Business type<input maxLength={120} value={profile.businessType} onChange={(event) => onChange({ ...profile, businessType: event.target.value })} /></label>
      <label>Contact email<input type="email" maxLength={320} value={profile.contactEmail} onChange={(event) => onChange({ ...profile, contactEmail: event.target.value })} /></label>
      <label>Phone<input maxLength={50} value={profile.phone} onChange={(event) => onChange({ ...profile, phone: event.target.value })} /></label>
      <label>Business address<textarea maxLength={500} value={profile.address} onChange={(event) => onChange({ ...profile, address: event.target.value })} /></label>
      <label>Time zone<input required maxLength={100} value={profile.timeZoneId} onChange={(event) => onChange({ ...profile, timeZoneId: event.target.value })} placeholder="e.g. Asia/Colombo" /></label>
      <label>Workspace slug<input readOnly value={profile.slug} /></label>
      <button className="primary-button" type="submit">Save profile</button>
    </form>
  )
}

function BranchesPanel({ branches, onCreate, onDeactivate }: {
  branches: Branch[]
  onCreate: (event: FormEvent<HTMLFormElement>) => Promise<void>
  onDeactivate: (branch: Branch) => Promise<void>
}) {
  return (
    <div className="org-panel-grid">
      <form className="org-card org-form" onSubmit={onCreate}>
        <div><p className="eyebrow">Locations</p><h3>Add a branch</h3></div>
        <label>Name<input name="name" required minLength={2} maxLength={200} /></label>
        <label>Branch code<input name="code" required minLength={2} maxLength={40} /></label>
        <label>Address<input name="address" maxLength={500} /></label>
        <label>Phone<input name="phone" maxLength={50} /></label>
        <button className="primary-button" type="submit">Add branch</button>
      </form>
      <div className="org-card">
        <div><p className="eyebrow">Organization branches</p><h3>{branches.length} locations</h3></div>
        <div className="org-list">{branches.map((branch) => <article key={branch.id}>
          <div><strong>{branch.name}</strong><small>{branch.code} · {branch.address || 'No address'}</small><small>{branch.isActive ? 'Active' : 'Inactive'}</small></div>
          {branch.isActive && <button className="secondary-button" type="button" onClick={() => void onDeactivate(branch)}>Deactivate</button>}
        </article>)}</div>
      </div>
    </div>
  )
}

function TeamPanel({ members, invitations, customRoles, branches, onUpdate, onInvite, onRevoke }: {
  members: Member[]
  invitations: Invitation[]
  customRoles: CustomRole[]
  branches: Branch[]
  onUpdate: (event: FormEvent<HTMLFormElement>, member: Member) => Promise<void>
  onInvite: (event: FormEvent<HTMLFormElement>) => Promise<void>
  onRevoke: (invitation: Invitation) => Promise<void>
}) {
  return (
    <div className="org-panel-grid">
      <form className="org-card org-form" onSubmit={onInvite}>
        <div><p className="eyebrow">Memberships</p><h3>Invite a team member</h3></div>
        <label>Email<input name="email" required type="email" maxLength={320} /></label>
        <label>Role<select name="role" defaultValue="Manager"><option>Manager</option><option>Technician</option><option>Admin</option></select></label>
        <label className="org-check"><input name="allBranches" type="checkbox" defaultChecked /> Give access to all branches</label>
        <label>Restrict to branches<select name="branchIds" multiple size={Math.min(4, Math.max(branches.length, 2))}>{branches.map((branch) =>
          <option value={branch.id} key={branch.id}>{branch.name} ({branch.code})</option>)}</select></label>
        <small>When limited branches are selected, clear the all-branches option.</small>
        <button className="primary-button" type="submit">Create invitation link</button>
      </form>
      <div className="org-card">
        <div><p className="eyebrow">Organization access</p><h3>{members.length} memberships</h3></div>
        <div className="org-list">{members.map((member) => member.role === 'Customer'
          ? <article key={member.id}><div><strong>{member.name}</strong><small>{member.email} · Customer portal account</small></div></article>
          : <form className="org-member" key={member.id} onSubmit={(event) => void onUpdate(event, member)}>
          <strong>{member.name}</strong><small>{member.email}</small>
          <label>Role<select name="role" defaultValue={member.role} disabled={member.role === 'Owner'}>
            <option>Owner</option><option>Admin</option><option>Manager</option><option>Technician</option>
          </select></label>
          {(member.role === 'Manager' || member.role === 'Technician') &&
            <label>Custom role<select name="customRoleId" defaultValue={member.customRoleId ?? ''}>
              <option value="">Default {member.role} permissions</option>
              {customRoles.filter((role) => role.isActive && role.baseRole === member.role).map((role) =>
                <option value={role.id} key={role.id}>{role.name}</option>)}
            </select></label>}
          <label>Status<select name="status" defaultValue={member.status}><option>Active</option><option>Suspended</option></select></label>
          <label className="org-check"><input type="checkbox" name="isAllBranches" value="all" defaultChecked={member.isAllBranches} /> All branches</label>
          <label>Branch access<select name="branchIds" multiple size={Math.min(3, Math.max(branches.length, 2))} defaultValue={member.branchIds}>{branches.map((branch) =>
            <option value={branch.id} key={branch.id}>{branch.name}</option>)}</select></label>
          <button className="secondary-button" type="submit">Save access</button>
        </form>)}</div>
        <div className="org-list org-invitations"><h4>Invitations</h4>{invitations.map((invite) => <article key={invite.id}>
          <div><strong>{invite.email}</strong><small>{invite.role} · {invite.status} · expires {new Date(invite.expiresAt).toLocaleDateString()}</small></div>
          {invite.status === 'Pending' && <button className="secondary-button" type="button" onClick={() => void onRevoke(invite)}>Revoke</button>}
        </article>)}</div>
      </div>
    </div>
  )
}

function HoursPanel({ hours, onChange, onSubmit }: {
  hours: BusinessHour[]
  onChange: (hours: BusinessHour[]) => void
  onSubmit: (event: FormEvent) => Promise<void>
}) {
  const byDay = new Map(hours.map((hour) => [hour.dayOfWeek, hour]))
  const values = dayNames.map((_, day) => byDay.get(day) ?? {
    dayOfWeek: day, opensAt: '09:00', closesAt: '17:00', isClosed: day === 0 || day === 6,
  })
  return (
    <form className="org-card org-form" onSubmit={onSubmit}>
      <div><p className="eyebrow">Weekly schedule</p><h3>Business hours</h3></div>
      <div className="hours-grid">{values.map((hour) => <div className="hours-row" key={hour.dayOfWeek}>
        <strong>{dayNames[hour.dayOfWeek]}</strong>
        <label className="org-check"><input type="checkbox" checked={!hour.isClosed} onChange={(event) =>
          onChange(values.map((item) => item.dayOfWeek === hour.dayOfWeek ? { ...item, isClosed: !event.target.checked } : item))} /> Open</label>
        <label>Opens<input type="time" value={hour.opensAt.slice(0, 5)} disabled={hour.isClosed} onChange={(event) =>
          onChange(values.map((item) => item.dayOfWeek === hour.dayOfWeek ? { ...item, opensAt: event.target.value } : item))} /></label>
        <label>Closes<input type="time" value={hour.closesAt.slice(0, 5)} disabled={hour.isClosed} onChange={(event) =>
          onChange(values.map((item) => item.dayOfWeek === hour.dayOfWeek ? { ...item, closesAt: event.target.value } : item))} /></label>
        {hour.isClosed && <span>Closed</span>}
      </div>)}</div>
      <button className="primary-button" type="submit">Save business hours</button>
    </form>
  )
}

function HolidaysPanel({ holidays, onAdd, onDelete }: {
  holidays: Holiday[]
  onAdd: (event: FormEvent<HTMLFormElement>) => Promise<void>
  onDelete: (holiday: Holiday) => Promise<void>
}) {
  return (
    <div className="org-panel-grid">
      <form className="org-card org-form" onSubmit={onAdd}>
        <div><p className="eyebrow">Closures</p><h3>Add a holiday</h3></div>
        <label>Date<input type="date" name="date" required /></label>
        <label>Name<input name="name" required minLength={2} maxLength={200} /></label>
        <button className="primary-button" type="submit">Add holiday</button>
      </form>
      <div className="org-card"><div><p className="eyebrow">Calendar</p><h3>{holidays.length} holidays</h3></div>
        <div className="org-list">{holidays.map((holiday) => <article key={holiday.id}>
          <div><strong>{holiday.name}</strong><small>{new Date(`${holiday.date}T00:00:00`).toLocaleDateString()}</small></div>
          <button className="secondary-button" type="button" onClick={() => void onDelete(holiday)}>Remove</button>
        </article>)}</div>
      </div>
    </div>
  )
}

function CategoriesPanel({ categories, onAdd, onToggle }: {
  categories: ServiceCategory[]
  onAdd: (event: FormEvent<HTMLFormElement>) => Promise<void>
  onToggle: (category: ServiceCategory) => Promise<void>
}) {
  return (
    <div className="org-panel-grid">
      <form className="org-card org-form" onSubmit={onAdd}>
        <div><p className="eyebrow">Service catalog</p><h3>Add a category</h3></div>
        <label>Name<input name="name" required minLength={2} maxLength={100} /></label>
        <label>Description<textarea name="description" maxLength={500} /></label>
        <button className="primary-button" type="submit">Add category</button>
      </form>
      <div className="org-card"><div><p className="eyebrow">Request classification</p><h3>{categories.length} categories</h3></div>
        <div className="org-list">{categories.map((category) => <article key={category.id}>
          <div><strong>{category.name}</strong><small>{category.description || 'No description'} · {category.isActive ? 'Active' : 'Inactive'}</small></div>
          <button className="secondary-button" type="button" onClick={() => void onToggle(category)}>{category.isActive ? 'Deactivate' : 'Activate'}</button>
        </article>)}</div>
      </div>
    </div>
  )
}

function LifecyclePanel({ profile, onChange }: { profile: Profile; onChange: (status: string) => Promise<void> }) {
  return (
    <div className="org-card lifecycle-panel">
      <p className="eyebrow">Organization lifecycle</p><h3>Status: {profile.status}</h3>
      <p>Suspending blocks new workspace access. Archiving is permanent and cannot be undone.</p>
      <div className="lifecycle-actions">
        {profile.status === 'Active' && <button className="secondary-button" type="button" onClick={() => void onChange('Suspended')}>Suspend organization</button>}
        {profile.status === 'Suspended' && <button className="primary-button" type="button" onClick={() => void onChange('Active')}>Reactivate organization</button>}
        {profile.status !== 'Archived' && <button className="danger-button" type="button" onClick={() => void onChange('Archived')}>Archive organization</button>}
      </div>
    </div>
  )
}

function formValue(form: HTMLFormElement, name: string): string {
  return String(new FormData(form).get(name) ?? '').trim()
}
