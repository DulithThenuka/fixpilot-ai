# FixPilot AI

FixPilot AI is a web-first field service and operations management SaaS platform. This repository contains a React + TypeScript frontend, modular ASP.NET Core backend, PostgreSQL database, and Docker Compose setup. Modules 1–4 cover organization workspaces, the customer-to-technician workflow, customer relationship management, and intelligent service-request operations. Core Foundation Part 1 also includes authentication and access control.

See [docs/project-scope.md](docs/project-scope.md) for product scope, boundaries, provider requirements, and remaining production-readiness gaps.

## Project structure

```text
fixpilot-ai/
├── backend/
│   ├── FixPilot.API/
│   ├── FixPilot.Application/
│   ├── FixPilot.Domain/
│   ├── FixPilot.Infrastructure/
│   └── FixPilot.Tests/
├── frontend/
├── database/
├── docs/
└── compose.yaml
```

## Run locally

Prerequisites:

- Docker Desktop
- .NET 10 SDK
- Node.js 24+

Start all services:

```powershell
docker compose up --build
```

Open:

- Frontend: http://localhost:5173
- API health: http://localhost:8080/api/health
- OpenAPI: http://localhost:8080/openapi/v1.json

The Compose stack is for development only. It uses a development-only JWT signing key and persisted local data-protection keys. Production must provide a private `Jwt__Key` of at least 32 bytes, the real `Frontend__Origin`, a protected persistent data-protection key ring, secure database credentials, SMTP settings, and a ClamAV host before enabling attachment uploads.

In Development, email verification and password-reset links are returned as preview links when SMTP is not configured. In production, configure `Email__Smtp__Host`, `Email__From`, and the required SMTP credentials. Organization invitations are generated as shareable links; invitation email delivery is not implemented.

## Run without Docker

Start PostgreSQL with Docker Compose:

```powershell
docker compose up postgres
```

Start the API:

```powershell
cd backend
dotnet run --project FixPilot.API
```

Start the frontend:

```powershell
cd frontend
copy .env.example .env
npm install
npm run dev
```

## Quality checks

```powershell
dotnet build backend/FixPilot.slnx
dotnet test backend/FixPilot.slnx
npm run build --prefix frontend
```

## Module 1 — organization workspace foundation

- Organization onboarding with owner account creation and secure password hashing
- Organization profiles, time zones, and active/suspended/archived lifecycle
- Organization memberships with owner, admin, manager, and technician roles
- Workspace-aware sign-in and switching for users with multiple memberships
- Hashed, expiring invitations with acceptance and revocation
- Branch management and membership branch-access scopes
- Business hours, holidays, and organization-specific service categories
- Organization dashboard counts and API-enforced tenant/role checks
- Idempotent PostgreSQL schema initialization for fresh and existing databases

## Module 2 — customer and technician workflow

- Technician-only work queues containing requests assigned to the signed-in technician
- Technician progress updates with optional work minutes and customer-visible notes
- Completion submission for manager review, with approval, closure, and rework
- Request activity history with actor, timestamp, status changes, and visibility controls
- Customer request timelines that exclude internal notes and pending completion details
- Approved customer-facing resolution summaries
- Request state transition validation and existing-database schema initialization

## Module 3 — customer relationship management

- Searchable, filterable, paged customer directory and customer profile management
- Customer types, lifecycle statuses, preferred contact details, and duplicate review
- Multiple customer contacts and service sites, with customer-site-linked service requests
- Customer service history, communications log, private/customer-visible notes, and tags
- Complaint registration, status history, investigation, resolution, and feedback reporting
- Explicit customer-portal memberships with tenant- and customer-scoped access
- CSV customer import preview, row validation, import history, and filtered export
- Additive PostgreSQL schema initialization for existing Module 2 databases

## Module 4 — intelligent service request management

- Request type and source capture, severity, priority reasons, and rule-based classification labels
- Duplicate-request suggestions and explicit duplicate linking
- Workload- and skill-based technician assignment suggestions
- Internal and customer-visible request comments
- Request attachments with content validation and mandatory ClamAV scanning
- Customer request comments, attachment downloads, and eligible-request cancellation
- Business-hours SLA targets, pause/resume, breach/escalation history, and policy configuration
- Request analytics by status, category, priority, source, daily volume, and SLA performance

## Core Foundation Part 1 — authentication and access control

- Email verification before new-account sign-in and one-time password-reset links
- Adaptive password hashing, persisted login lockouts, and per-IP authentication rate limits
- Short-lived JWT access tokens with hashed, rotating refresh tokens in an HttpOnly cookie
- Session inventory and revocation, including revocation after password or role changes
- Optional authenticator-app TOTP MFA with protected secrets
- Login/security event history and first-seen network-address alerts
- Default-role permission overrides and organization-specific Manager/Technician custom roles
- Suspended memberships revoke active sessions; API authorization enforces permission claims

## Implemented MVP workflow

- JWT sign-in and demo organization seed data
- Tenant-scoped organization, customer, technician, and request records
- Admin/owner organization profile editing; workspace slug remains unchanged
- Rule-based request classification and priority assessment; no external AI provider is configured
- Service-request creation and status workflow
- Intelligent technician assignment
- Operations dashboard and live request views
- Responsive React login and SaaS workspace

## Customer Portal

- Customer-role JWT sign-in
- Tenant- and customer-scoped request history
- Customer request submission
- Open, active, and completed request metrics
- Request status timeline
- Print-ready service request details

Customer demo account:

- Email: `facilities@harborview.com`
- Password: `demo123`

## Implementation status and remaining work

Modules 1 and 2 have been exercised against the Docker Compose stack. This is not a
production-readiness claim: versioned EF Core migrations, automated API integration
tests, invitation email delivery, comprehensive audit history, and branch-level
filtering of existing customer/technician/request records remain future work.

The technician workflow records text and work minutes; technician evidence uploads and
notifications are not included. Existing requests created before Module 2 do not have
historical activity entries.

Module 3 CRM APIs and the customer-management interface are implemented. The frontend
includes customer profiles, service history, complaints, feedback, and import/export.
Asset and contract management, saved-segment analytics, CRM-specific file attachments,
outbound customer communications, and advanced AI customer insights remain outside
Module 3.

Module 4 adds request-level comments, attachments, duplicate handling, assignment
suggestions, business-hours SLAs, escalation records, and analytics. Core Part 1 adds
verification, password recovery, MFA, rotating sessions, login-security events, and
custom organization roles. Attachment uploads deliberately fail until a ClamAV daemon
is configured; classification remains deterministic rules, not a hosted AI model.

The application is **not production-ready**. Fresh startup and the upgrade from a
Module 3 schema were exercised in isolated runtime validation; versioned migrations
and rollback procedures are still missing. SMTP, invitation email, ClamAV, production
key management, backup/restore, monitoring, privacy retention, and broader
tenant/authorization integration tests must be completed before a production
deployment. See [docs/project-scope.md](docs/project-scope.md) for the detailed gaps.
