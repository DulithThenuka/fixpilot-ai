# FixPilot AI

FixPilot AI is a web-first field service and operations management SaaS platform. This repository contains the foundation milestone: a React + TypeScript frontend, modular ASP.NET Core backend, PostgreSQL database, Docker Compose setup, and initial organization tenant entity.

See [docs/project-scope.md](docs/project-scope.md) for the product definition, target users, release scope, non-functional requirements, AI boundaries, milestones, and current implementation gaps.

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

## Implemented MVP workflow

- JWT sign-in and demo organization seed data
- Tenant-scoped organization, customer, technician, and request records
- Admin/owner organization profile editing; workspace slug remains unchanged
- AI-assisted request classification and priority assessment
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

## Module 3 — customer relationship management

- Searchable, filterable, paged customer directory and customer profile management
- Customer types, lifecycle statuses, preferred contact details, and duplicate review
- Multiple customer contacts and service sites, with customer-site-linked service requests
- Customer service history, communications log, private/customer-visible notes, and tags
- Complaint registration, status history, investigation, resolution, and feedback reporting
- Explicit customer-portal memberships with tenant- and customer-scoped access
- CSV customer import preview, row validation, import history, and filtered export
- Additive PostgreSQL schema initialization for existing Module 2 databases

## Module 1 status and remaining work

Module 1 API and frontend flows are implemented and have been exercised against the
Docker Compose stack. This is not a production-readiness claim: versioned EF Core
migrations, automated API integration tests, email delivery for invitations, audit
history, and branch-level filtering of existing customer/technician/request records
remain future work. See [docs/project-scope.md](docs/project-scope.md) for the full
scope and delivery gaps.

Module 2 customer-to-technician-to-manager workflow has also been exercised against
Docker Compose. Binary evidence uploads and notifications are not included; there is
no configured file-storage or email provider. Existing requests created before Module 2
do not have historical activity entries.
