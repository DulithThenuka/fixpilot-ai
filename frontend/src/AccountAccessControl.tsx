import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type CustomRole = {
  id: string
  name: string
  baseRole: string
  isActive: boolean
  permissions: string[]
}

const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'

export function AccountAccessControl({ token, onRolesChanged }: {
  token: string
  onRolesChanged: () => Promise<void>
}) {
  const [catalog, setCatalog] = useState<string[]>([])
  const [customRoles, setCustomRoles] = useState<CustomRole[]>([])
  const [selectedBaseRole, setSelectedBaseRole] = useState('Manager')
  const [basePermissions, setBasePermissions] = useState<string[]>([])
  const [roleName, setRoleName] = useState('')
  const [customBaseRole, setCustomBaseRole] = useState('Manager')
  const [customPermissions, setCustomPermissions] = useState<string[]>([])
  const [editing, setEditing] = useState<CustomRole | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [busy, setBusy] = useState(false)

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

  const loadRoles = useCallback(async () => {
    const [names, roles] = await Promise.all([
      request<string[]>('/api/permissions/catalog'),
      request<CustomRole[]>('/api/permissions/custom-roles'),
    ])
    setCatalog(names)
    setCustomRoles(roles)
  }, [request])

  const loadBasePermissions = useCallback(async (role: string) => {
    const result = await request<{ permissions: { name: string; granted: boolean }[] }>(
      `/api/permissions/${encodeURIComponent(role)}`)
    setBasePermissions(result.permissions.filter((permission) => permission.granted)
      .map((permission) => permission.name))
  }, [request])

  useEffect(() => {
    void Promise.all([loadRoles(), loadBasePermissions(selectedBaseRole)])
      .catch((reason: unknown) => setError(
        reason instanceof Error ? reason.message : 'Could not load access-control settings.'))
  }, [loadBasePermissions, loadRoles, selectedBaseRole])

  function togglePermission(
    permission: string,
    current: string[],
    setCurrent: (next: string[]) => void,
  ) {
    setCurrent(current.includes(permission)
      ? current.filter((item) => item !== permission)
      : [...current, permission])
  }

  async function saveBasePermissions(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await request(`/api/permissions/${encodeURIComponent(selectedBaseRole)}`, {
        method: 'PUT',
        body: JSON.stringify({ permissions: basePermissions }),
      })
      setNotice(`Permissions saved for ${selectedBaseRole}. Members of this role must sign in again.`)
      await loadBasePermissions(selectedBaseRole)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not save role permissions.')
    } finally {
      setBusy(false)
    }
  }

  async function saveCustomRole(event: FormEvent) {
    event.preventDefault()
    setBusy(true)
    setError('')
    setNotice('')
    try {
      if (editing) {
        await request(`/api/permissions/custom-roles/${editing.id}`, {
          method: 'PUT',
          body: JSON.stringify({
            name: roleName,
            baseRole: editing.baseRole,
            isActive: editing.isActive,
            permissions: customPermissions,
          }),
        })
        setNotice(`Custom role "${roleName}" updated. Members must sign in again.`)
      } else {
        await request('/api/permissions/custom-roles', {
          method: 'POST',
          body: JSON.stringify({
            name: roleName,
            baseRole: customBaseRole,
            permissions: customPermissions,
          }),
        })
        setNotice(`Custom role "${roleName}" created.`)
      }
      setEditing(null)
      setRoleName('')
      setCustomPermissions([])
      await loadRoles()
      await onRolesChanged()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not save the custom role.')
    } finally {
      setBusy(false)
    }
  }

  function editRole(role: CustomRole) {
    setEditing(role)
    setRoleName(role.name)
    setCustomBaseRole(role.baseRole)
    setCustomPermissions(role.permissions)
  }

  async function deleteRole(role: CustomRole) {
    if (!window.confirm(`Delete the custom role "${role.name}"?`))
      return
    setError('')
    setNotice('')
    try {
      await request(`/api/permissions/custom-roles/${role.id}`, { method: 'DELETE' })
      setNotice(`Custom role "${role.name}" deleted.`)
      await loadRoles()
      await onRolesChanged()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not delete the custom role.')
    }
  }

  async function setRoleActive(role: CustomRole, isActive: boolean) {
    setError('')
    setNotice('')
    try {
      await request(`/api/permissions/custom-roles/${role.id}`, {
        method: 'PUT',
        body: JSON.stringify({
          name: role.name,
          isActive,
          permissions: role.permissions,
        }),
      })
      setNotice(`Custom role "${role.name}" ${isActive ? 'activated' : 'deactivated'}.`)
      await loadRoles()
      await onRolesChanged()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not update the custom role.')
    }
  }

  return (
    <section className="access-control">
      <header className="access-intro">
        <div><p className="eyebrow">Organization access</p><h3>Roles & permissions</h3></div>
        <p>Set permission grants for staff roles and create organization-specific role profiles.</p>
      </header>
      {error && <p className="org-error" role="alert">{error}</p>}
      {notice && <p className="org-notice" role="status">{notice}</p>}

      <form className="org-card org-form" onSubmit={(event) => void saveBasePermissions(event)}>
        <div><p className="eyebrow">Default role permissions</p><h3>Configure access</h3></div>
        <label>Staff role<select value={selectedBaseRole} onChange={(event) => setSelectedBaseRole(event.target.value)}>
          <option value="Manager">Manager</option>
          <option value="Technician">Technician</option>
        </select></label>
        <PermissionList catalog={catalog} selected={basePermissions}
          onToggle={(permission) => togglePermission(permission, basePermissions, setBasePermissions)} />
        <button className="primary-button" disabled={busy}>Save default permissions</button>
      </form>

      <div className="access-custom-grid">
        <form className="org-card org-form" onSubmit={(event) => void saveCustomRole(event)}>
          <div><p className="eyebrow">{editing ? 'Edit role' : 'Custom roles'}</p>
            <h3>{editing ? `Update ${editing.name}` : 'Create a custom role'}</h3></div>
          <label>Role name<input value={roleName} onChange={(event) => setRoleName(event.target.value)}
            minLength={2} maxLength={80} required /></label>
          <label>Base staff role<select value={editing?.baseRole ?? customBaseRole}
            disabled={Boolean(editing)} onChange={(event) => setCustomBaseRole(event.target.value)}>
            <option value="Manager">Manager</option><option value="Technician">Technician</option>
          </select></label>
          <PermissionList catalog={catalog} selected={customPermissions}
            onToggle={(permission) => togglePermission(permission, customPermissions, setCustomPermissions)} />
          <div className="access-actions">
            <button className="primary-button" disabled={busy}>{editing ? 'Save custom role' : 'Create custom role'}</button>
            {editing && <button className="secondary-button" type="button" onClick={() => {
              setEditing(null)
              setRoleName('')
              setCustomPermissions([])
            }}>Cancel</button>}
          </div>
        </form>
        <section className="org-card">
          <div><p className="eyebrow">Saved roles</p><h3>{customRoles.length} custom roles</h3></div>
          <div className="org-list">
            {customRoles.map((role) => <article key={role.id}>
              <div><strong>{role.name} · {role.baseRole}</strong>
                <small>{role.permissions.length} permissions · {role.isActive ? 'Active' : 'Inactive'}</small></div>
              <div className="access-actions">
                <button className="secondary-button" type="button" onClick={() => editRole(role)}>Edit</button>
                <button className="secondary-button" type="button"
                  onClick={() => void setRoleActive(role, !role.isActive)}>
                  {role.isActive ? 'Deactivate' : 'Activate'}
                </button>
                <button className="danger-button" type="button" onClick={() => void deleteRole(role)}>Delete</button>
              </div>
            </article>)}
            {customRoles.length === 0 && <p>No custom roles yet.</p>}
          </div>
        </section>
      </div>
    </section>
  )
}

function PermissionList({ catalog, selected, onToggle }: {
  catalog: string[]
  selected: string[]
  onToggle: (permission: string) => void
}) {
  return <fieldset className="permission-list">
    <legend>Permissions</legend>
    {catalog.map((permission) => <label key={permission}>
      <input type="checkbox" checked={selected.includes(permission)}
        onChange={() => onToggle(permission)} />
      <span>{permission}</span>
    </label>)}
  </fieldset>
}
