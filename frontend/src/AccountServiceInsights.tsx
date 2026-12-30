import { useCallback, useEffect, useState } from 'react'
import type { FormEvent } from 'react'

type Count = { name: string; count: number }
type Analytics = {
  from: string
  to: string
  totalRequests: number
  openRequests: number
  requestsWithSlaBreach: number
  averageResponseMinutes: number | null
  averageResolutionMinutes: number | null
  byStatus: Count[]
  byCategory: Count[]
  byPriority: Count[]
  bySource: Count[]
  dailyVolume: Count[]
}
type SlaPolicy = {
  priority: string
  responseMinutes: number
  resolutionMinutes: number
  escalateAfterMinutes: number
  updatedAt: string
}

const apiUrl = import.meta.env.VITE_API_URL ?? 'http://localhost:8080'
const day = (date: Date) => date.toISOString().slice(0, 10)

export function AccountServiceInsights({ token }: { token: string }) {
  const to = new Date()
  const from = new Date(to)
  from.setDate(from.getDate() - 29)
  const [fromDate, setFromDate] = useState(day(from))
  const [toDate, setToDate] = useState(day(to))
  const [analytics, setAnalytics] = useState<Analytics | null>(null)
  const [policies, setPolicies] = useState<SlaPolicy[]>([])
  const [policyError, setPolicyError] = useState('')
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [loading, setLoading] = useState(false)

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    const start = new Date(`${fromDate}T00:00:00`)
    const end = new Date(`${toDate}T00:00:00`)
    end.setDate(end.getDate() + 1)
    if (Number.isNaN(start.getTime()) || Number.isNaN(end.getTime()) || start >= end) {
      setLoading(false)
      setError('Choose a valid date range.')
      return
    }

    try {
      const analyticsResponse = await fetch(
        `${apiUrl}/api/requests/analytics?from=${encodeURIComponent(start.toISOString())}&to=${encodeURIComponent(end.toISOString())}`,
        { headers: { Authorization: `Bearer ${token}` } })
      const analyticsBody = await analyticsResponse.json().catch(() => null)
      if (!analyticsResponse.ok)
        throw new Error(analyticsBody?.message ?? `Analytics request failed (${analyticsResponse.status}).`)
      setAnalytics(analyticsBody as Analytics)

      const policyResponse = await fetch(`${apiUrl}/api/requests/sla-policies`, {
        headers: { Authorization: `Bearer ${token}` },
      })
      const policyBody = await policyResponse.json().catch(() => null)
      if (policyResponse.ok) {
        setPolicies(policyBody as SlaPolicy[])
        setPolicyError('')
      } else {
        setPolicies([])
        setPolicyError(policyBody?.message ?? 'Your role cannot manage SLA policies.')
      }
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not load service analytics.')
    } finally {
      setLoading(false)
    }
  }, [fromDate, toDate, token])

  useEffect(() => { void load() }, [load])

  async function savePolicy(event: FormEvent<HTMLFormElement>, policy: SlaPolicy) {
    event.preventDefault()
    const form = event.currentTarget
    setError('')
    setNotice('')
    try {
      const response = await fetch(
        `${apiUrl}/api/requests/sla-policies/${encodeURIComponent(policy.priority)}`, {
          method: 'PUT',
          headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
          body: JSON.stringify({
            responseMinutes: Number(formValue(form, 'responseMinutes')),
            resolutionMinutes: Number(formValue(form, 'resolutionMinutes')),
            escalateAfterMinutes: Number(formValue(form, 'escalateAfterMinutes')),
          }),
        })
      const body = await response.json().catch(() => null)
      if (!response.ok)
        throw new Error(body?.message ?? `Could not save SLA policy (${response.status}).`)
      setNotice(`${policy.priority} SLA policy saved.`)
      await load()
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Could not save SLA policy.')
    }
  }

  return (
    <section className="insights-page">
      <header className="security-intro">
        <div><p className="eyebrow">Service operations</p><h2>Analytics & SLAs</h2></div>
        <p>Review workload, response performance, and business-hour SLA targets.</p>
      </header>
      <form className="insights-range" onSubmit={(event) => {
        event.preventDefault()
        void load()
      }}>
        <label>From<input type="date" value={fromDate} onChange={(event) => setFromDate(event.target.value)} required /></label>
        <label>To<input type="date" value={toDate} onChange={(event) => setToDate(event.target.value)} required /></label>
        <button className="secondary-button" disabled={loading}>{loading ? 'Loading…' : 'Update analytics'}</button>
      </form>
      {error && <p className="form-error" role="alert">{error}</p>}
      {notice && <p className="security-notice" role="status">{notice}</p>}
      {analytics && <>
        <div className="insights-metrics">
          <article><span>Total requests</span><strong>{analytics.totalRequests}</strong></article>
          <article><span>Open requests</span><strong>{analytics.openRequests}</strong></article>
          <article><span>SLA-breached requests</span><strong>{analytics.requestsWithSlaBreach}</strong></article>
          <article><span>Avg. response</span><strong>{formatMinutes(analytics.averageResponseMinutes)}</strong></article>
          <article><span>Avg. resolution</span><strong>{formatMinutes(analytics.averageResolutionMinutes)}</strong></article>
        </div>
        <div className="insights-grid">
          <CountPanel title="By status" items={analytics.byStatus} />
          <CountPanel title="By category" items={analytics.byCategory} />
          <CountPanel title="By priority" items={analytics.byPriority} />
          <CountPanel title="By source" items={analytics.bySource} />
          <CountPanel title="Daily volume" items={analytics.dailyVolume} />
        </div>
      </>}

      <section className="security-card">
        <div><h3>Business-hour SLA policies</h3>
          <p>Targets are calculated using the organization time zone, working hours, and holidays.</p></div>
        {policyError && <p className="form-error" role="status">{policyError}</p>}
        <div className="sla-policy-list">{policies.map((policy) => <form key={policy.priority}
          className="sla-policy" onSubmit={(event) => void savePolicy(event, policy)}>
          <strong>{policy.priority}</strong>
          <label>First response (minutes)<input name="responseMinutes" type="number" min={1} max={525600}
            defaultValue={policy.responseMinutes} required /></label>
          <label>Resolution (minutes)<input name="resolutionMinutes" type="number" min={1} max={525600}
            defaultValue={policy.resolutionMinutes} required /></label>
          <label>Escalate after (minutes)<input name="escalateAfterMinutes" type="number" min={1} max={525600}
            defaultValue={policy.escalateAfterMinutes} required /></label>
          <button className="secondary-button">Save</button>
        </form>)}
          {policies.length === 0 && !policyError && <p>Loading SLA policies…</p>}
        </div>
      </section>
    </section>
  )
}

function CountPanel({ title, items }: { title: string; items: Count[] }) {
  const maximum = Math.max(...items.map((item) => item.count), 1)
  return <section className="security-card insights-panel">
    <h3>{title}</h3>
    {items.length === 0 ? <p>No data in this date range.</p> : items.map((item) => <div className="insight-row" key={item.name}>
      <span>{item.name}</span><div><i style={{ width: `${Math.max(4, item.count / maximum * 100)}%` }} /></div><strong>{item.count}</strong>
    </div>)}
  </section>
}

function formatMinutes(minutes: number | null): string {
  if (minutes === null)
    return '—'
  if (minutes < 60)
    return `${Math.round(minutes)} min`
  return `${(minutes / 60).toFixed(1)} hr`
}

function formValue(form: HTMLFormElement, name: string): string {
  return String(new FormData(form).get(name) ?? '').trim()
}
