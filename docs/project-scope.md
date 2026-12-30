# FixPilot AI — Product Scope

## Product definition

FixPilot AI is a web-first service operations platform for small and medium-sized field-service businesses. It brings customer requests, dispatch, technician updates, and service history into one tenant-isolated workspace.

The initial target segment is local IT support, network maintenance, equipment repair, and facilities-service providers with small dispatch teams. This segment is a working product hypothesis and should be validated through customer interviews before pricing or industry-specific commitments.

### Product promise

Help a service team move a request from customer submission to verified resolution with less manual coordination and clear status visibility for the customer.

## Users and permissions

| User | Primary responsibilities |
| --- | --- |
| Platform operator | Provision and support organizations; manage platform-level health |
| Organization owner/admin | Configure the company, invite team members, and manage access |
| Dispatcher/manager | Review, prioritize, assign, and monitor service requests |
| Technician | View assigned work, update progress, record work performed, and submit completion evidence |
| Customer | Submit requests and see only their own organization's service history and progress |

Authorization must be enforced by the API. Hiding a screen or record in the frontend is not a security boundary.

## Core workflow

1. A service business creates an organization and configures its team.
2. A customer submits a request through the portal or a staff member records it.
3. The system classifies the request and suggests a category and priority.
4. A dispatcher reviews the request and assigns a suitable available technician.
5. The technician updates the job status and records findings, time, and evidence.
6. The dispatcher reviews the work and closes the request.
7. The customer can view the status and service history; the business can review operational metrics.

AI recommendations support this workflow but do not make high-impact assignments, status changes, or closure decisions without an authorized human.

## Scope for the first production release

### P0 — Reliable service operations

- Organization onboarding, membership, invitations, and role-based authorization
- Secure sign-in and account lifecycle
- Tenant isolation across every organization-owned record and API query
- Customer and technician directory, including technician skills and availability
- Service-request creation, validation, prioritization, assignment, and status workflow
- Request activity history with actor and timestamp
- Customer portal for request submission and customer-scoped status/history
- Manager dashboard for open work, workload, critical requests, and completion
- Responsive technician experience for viewing assigned work and updating progress
- PostgreSQL schema migrations, backup/restore procedure, and safe configuration
- Audit events for assignment, priority, status, and closure changes

### P1 — AI assistance and communications

- Provider-independent AI service for category, urgency, summary, and required-skill suggestions
- Structured response validation, timeouts, retries, provider fallback, and usage/cost logging
- Human review of AI suggestions; low-confidence results remain unclassified or are visibly flagged
- Duplicate-request suggestions for dispatcher review
- Email notifications for submission, assignment, status changes, and closure
- Technician work notes, attachments, and customer-facing completion summary
- Basic operational reports, filters, and CSV export

### P2 — Differentiation and expansion

- Knowledge base with permission-aware document ingestion and citation-based troubleshooting
- Maintenance plans and asset service history
- Recurring maintenance reminders
- Customer satisfaction collection
- Advanced service-level and workload reporting
- Subscription plans and billing after customer demand is validated
- Offline-capable technician experience only after the web workflow is stable

## Explicitly out of scope for the first production release

- Native iOS or Android applications
- Autonomous AI dispatch, automatic priority changes, or automatic request closure
- Predictive maintenance claims before sufficient historical data and evaluation exist
- Microservices, Kubernetes, or a complex event-streaming platform
- Full accounting, inventory, payroll, or ERP functionality
- Public self-service subscription billing before pilot validation
- Multi-region deployment or contractual uptime guarantees before operational readiness

## Non-functional requirements

- **Isolation:** Every organization-owned record is scoped and authorization-checked server-side. Add tests that prove cross-tenant access is rejected.
- **Authentication:** Store passwords using a dedicated adaptive password-hashing algorithm; keep signing keys and provider credentials out of source control.
- **Least privilege:** Enforce role permissions on the API and deny access by default.
- **Auditability:** Record who changed important request fields and when; do not treat mutable current state as the sole history.
- **Reliability:** External AI and notification failures must not lose a customer request. Persist the request first and report integration failures clearly.
- **Privacy:** Collect only the personal and operational data needed for service delivery; define retention and deletion behavior before production use.
- **Accessibility:** Support keyboard navigation, visible focus, semantic forms, and readable contrast in core workflows.
- **Performance target:** For a pilot-sized tenant, common list and dashboard reads should target a p95 response time below 500 ms, excluding external integrations. Measure before claiming the target is met.
- **Deployment:** Provide reproducible container builds, environment-based configuration, health checks, database migration steps, and documented backup/restore.

## AI behavior and safety boundaries

- AI output is a recommendation, not an instruction or source of truth.
- Validate the response shape, category, priority, confidence range, and text length before storing it.
- Never let model output select a tenant, change permissions, or directly perform privileged operations.
- Show the recommendation and confidence to an authorized staff member for review.
- Treat customer text and uploaded documents as untrusted input.
- Track provider, model, latency, outcome, and token/cost usage without logging secrets.
- When a provider is unavailable or the result is invalid, retain the request and fall back to manual triage.

## Delivery milestones

The roadmap milestones below are delivery stages; product module numbering is tracked separately in the repository baseline.

| Milestone | Outcome | Exit criteria |
| --- | --- | --- |
| M0 — Running foundation | React, ASP.NET Core, PostgreSQL, and Docker run together | Clean build; health checks pass; setup works from a fresh clone |
| M1 — Secure operations | Real organization/user lifecycle, RBAC, migrations, customer/team/request workflows | Integration tests cover roles, tenant boundaries, and core state transitions |
| M2 — Customer and technician workflow | Portal submission/history, assignment, technician updates, and customer-visible closure | A complete request can be followed from submission through closure |
| M3 — Assisted triage | AI classification and duplicate suggestions with human review | Validated structured output, observable failures, and deterministic fallback |
| M4 — Pilot readiness | Notifications, audit history, reports, monitoring, and deployment runbook | End-to-end pilot checklist passes; backup/restore and security checks documented |
| M5 — Validated expansion | Knowledge base, maintenance, or billing based on pilot feedback | Feature selected using observed customer demand and measurable outcomes |

## Success measures for a pilot

Establish a baseline with pilot customers before setting improvement claims. Track:

- Median time from request submission to technician assignment
- Percentage of requests assigned within the agreed service target
- Median time to resolution by request category and priority
- Reopened and repeat-issue rates
- AI recommendation acceptance and correction rates
- Customer satisfaction after closure
- Weekly active dispatchers and technicians

The initial pilot goal is to learn whether the workflow saves coordination time and improves customer visibility—not to claim predictive or autonomous capabilities.

## Current repository baseline

The repository includes a Dockerized React, ASP.NET Core, and PostgreSQL application with the
initial service-request workflow and the following Module 1 organization capabilities:

- Owner-led organization registration, profile editing, time-zone selection, and lifecycle
  management (active, suspended, archived)
- Adaptive password hashing for new accounts, login, and multi-workspace sessions
- Organization memberships, role administration, expiring invitations, acceptance, and revocation
- Branch management and branch-scoped membership access
- Organization business hours, holidays, and service categories
- An organization dashboard and API-side role, membership, lifecycle, and tenant checks

Module 1 has been exercised against Docker Compose, including registration, profile and dashboard
reads, settings, invitation acceptance/revocation, branch scoping, role denial, workspace
switching, cross-tenant access denial, and suspend/reactivate behavior. These manual checks do
not replace an automated API integration-test suite.

Module 2 now provides an assigned-work technician portal, status-checked progress updates and
work-minute logging, customer-visible versus internal notes, completion submission, manager
approval or rework, customer-scoped activity history, and approved resolution summaries. The full
customer-to-technician-to-manager flow has been exercised against Docker Compose. Activity history
starts when Module 2 is deployed; older requests are not backfilled with fabricated events.

Module 3 adds a tenant-scoped CRM directory and customer profiles, including customer types and
statuses, duplicate review, contacts, sites, linked service history, communications, visibility-
controlled notes, complaints and status history, feedback reporting, customer tags, explicit
portal memberships, and previewable CSV import/export. Customer sites can be associated with
service requests. The schema initializer is additive for existing databases.

Module 4 extends service-request operations with request type/source/severity fields, duplicate
suggestions and links, assignment recommendations, internal and customer-visible comments,
validated attachments, cancellation/reopening, business-hours SLAs, pause/resume and escalation
history, policy configuration, and operational analytics. Attachment uploads require a configured
ClamAV service; files are stored in PostgreSQL in this implementation.

Core Foundation Part 1 adds verified-email sign-in, password recovery/change, adaptive password
hashing, MFA using TOTP, rate-limited login and lockout tracking, hashed rotating refresh tokens,
session listing/revocation, login-security events, permission overrides, and tenant-specific
custom Manager/Technician roles. Refresh tokens are HttpOnly cookies; access tokens have a
configured short lifetime. Development can return action-link previews when SMTP is unavailable.
Production requires SMTP, a private JWT key, and a persistent protected data-protection key ring.

The application is **not yet production-ready**. Remaining gaps include:

- Schema changes currently use `EnsureCreated` plus an idempotent PostgreSQL initializer; versioned
  EF Core migrations and a documented upgrade/rollback procedure are still needed.
- Email verification and recovery support SMTP configuration, but no production email provider is
  configured; organization invitations are shareable links and are not emailed.
- Attachment scanning returns an explicit service-unavailable error until ClamAV is configured;
  PostgreSQL-backed upload storage is not a scalable object-storage lifecycle.
- Production deployment must supply a private JWT signing key, TLS, a persistent and protected
  data-protection key ring, secure database secrets, and operational backup/restore.
- Branch access currently filters the branch list; existing customer, technician, and request
  records are not branch-linked and therefore do not support branch-level filtering.
- CRM does not yet include asset or service-contract management, saved-segment analytics,
  account-manager assignment workflows, file attachments, outbound customer communications,
  or AI-generated customer insights.
- Technician work-order evidence uploads and their storage lifecycle are not implemented;
  technicians can record textual work notes and minutes only. Module 4 request attachments are a
  separate staff/customer feature.
- Demo users and records are still initialized during login for the starter/demo workflow.
- AI triage remains deterministic keyword matching, not an external LLM integration.
- Notifications, billing, and knowledge-base/RAG workflows are not complete. Request attachments
  require ClamAV, and request classification remains deterministic rather than model-powered.
- Automated coverage is limited to focused service tests; tenant isolation, role changes, session
  rotation/reuse, action-token single use, invitation, lifecycle, SLA, and request-flow integration
  tests should be added before production use.

