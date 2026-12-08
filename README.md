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

## Current foundation

- Modular backend solution
- PostgreSQL/EF Core infrastructure
- Organization tenant aggregate
- CORS configuration
- Health endpoint
- React status dashboard
- Containerized API and frontend

## Implemented MVP workflow

- JWT sign-in and demo organization seed data
- Tenant-scoped organization, customer, technician, and request records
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
