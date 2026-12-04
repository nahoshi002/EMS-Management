# EMS NAH Management

**Internal management system for hospitals.** It covers organization, human resources, time & attendance, payroll, finance, medical
equipment and calibration, inventory, purchasing, documents, training, projects, risk, customer care and complaints. Staff use a web
app, customers use a portal, and employees use a mobile app. Every module shares one approval workflow engine and one permission model.

> **Status (2026-11-29):** code for all 8 phases of the [roadmap](docs/plan/roadmap.md) (phases 0–7) is complete. Next: the UAT server, the
> [192-case UAT plan](docs/plan/uat-plan-2026-11-22.md), parallel runs and go-live. Branch `develop` = development, `master` = releases.

---

## Features

| Area | Modules (code) | Highlights |
| --- | --- | --- |
| Platform | Organization (ORG), Accounts & permissions (IAM), Platform (SYS) | Branches, units, positions, unit heads/deputies; EMS accounts with OIDC sign-in, roles, permission scopes (Company/Unit/Self), delegation; multi-level approval workflows, Excel import/export, audit log, on-screen system settings |
| People | Human resources (HR), Credentials (CER), Training (TRN) | Employee records, contracts, decisions, probation, offboarding, self-service profile updates; practising licences with expiry reminders; courses, training commitments |
| Time & pay | Time & attendance (TIME), Payroll (PAY) | Shifts, hospital rostering, shift swaps; ZKTeco time clocks over IP; GPS punch in the mobile app; leave requests; formula-based payroll, payslips |
| Equipment | Equipment (AST), Equipment calibration (EQC) | Register, hand-over, maintenance, booking; calibration certificates; ineligible equipment is blocked at booking and again at start of use |
| Finance & supplies | Finance (FIN), Purchasing (PUR), Inventory (INV) | Budgets, commitments, payment requests, receivables/payables; requisitions, quotations, purchase orders, three-way match; warehouses, lots, expiry, stock counts |
| Documents | Documents (DOC) | Document registry, versions, publishing, assignments, read confirmations, retention; **VNPT SmartCA** digital signatures |
| Projects & risk | Projects (PRJ), Risk (RSK) | Projects, tasks, milestones, timesheets; risks, incidents, corrective actions |
| Customers | CRM, Complaints (CASE), Email & notifications (EML) | Customers, contacts, opportunities; care programmes over Email/SMS/**Zalo OA**, satisfaction surveys; complaints with SLAs, customer portal; in-app and push notifications |

Shared across all modules:
- a permission-driven dashboard;
- lists with paging, search, column filters and saved filters;
- Excel export, plus Excel/PDF reports in the Vietnamese administrative format (**Decree 30/2020**);
- maps of the attendance zones (Google Maps);
- admin override tools that require a reason and write to the audit log.

## Architecture

```text
  Browser (web, customer portal) ──HTTPS──► nginx (ems-web) ──► ems-api (ASP.NET Core, OIDC server) ──► SQL Server
  Mobile app (iOS/Android) ─────────HTTPS──────────────────►        │  writes Outbox in the same transaction  ▲
                                                                     ▼                                          │
                       ems-worker: Outbox, email/SMS/Zalo/push, reminders, time-clock pull, data retention ──────┘
```

- **Modular monolith.** There are 17 module folders (`src/Modules`). Each has its own SQL schema, DbContext and migrations. Modules call each
  other only through `I<X>ModuleApi` contracts ([ADR-0001](docs/adr/0001-modular-monolith.md)).
- **Outbox in SQL Server.** Business data, the audit log and events are written in one transaction; the worker processes events afterwards
  ([ADR-0004](docs/adr/0004-outbox-in-sql-server.md)).
- **Sign-in.** EMS accounts go through an OIDC server hosted inside the API (OpenIddict). Hospital AD single sign-on comes later
  ([ADR-0006](docs/adr/0006-oidc-server-in-api.md)).
- **Other decisions.** See [docs/adr](docs/adr/README.md).

## Technology

| Layer | Stack |
| --- | --- |
| API, worker | C# · .NET 10 · ASP.NET Core · EF Core 10 · OpenIddict · ClosedXML / MigraDoc (Excel, PDF) |
| Database | SQL Server 2022 (one schema per module) |
| Web | React 18 · TypeScript · Vite · Ant Design 5 · TanStack Query |
| Mobile | React Native · Expo SDK 58 · Expo Router |
| Testing | xUnit (unit, integration against a real SQL Server, architecture) · Vitest · Playwright · Jest |
| Delivery | Docker (nginx, ems-api, ems-worker) on an on-premises Linux server · GitHub Actions · GHCR |

## Repository layout

```text
src/        Ems.Api, Ems.Worker, Modules/<module>/{Domain,Application,Infrastructure,Contracts}, BuildingBlocks/
web/        web app (React) + e2e/ (Playwright)
mobile/     mobile app (Expo)
tests/      Ems.UnitTests, Ems.IntegrationTests, Ems.ArchitectureTests
tools/      ModelGen (code generation from the data model), LoadTest, RestoreCheck, TimeClockSimulator, dev-seed, UAT/docs tooling
deploy/     Dockerfiles, docker compose (test machine, UAT/production), SQL scripts, backup, env templates
docs/       source documents, data model, diagrams, module summaries, ADRs, plans, user guides
AGENTS.md   mandatory rules for people and AI coding agents (loaded by CLAUDE.md and .github/)
```

## Getting started

### Try it in GitHub Codespaces (nothing to install)

[![Open in GitHub Codespaces](https://github.com/codespaces/badge.svg)](https://codespaces.new/nahoshi002/EMS-Management?quickstart=1)

Runs the whole system (SQL Server, API, Worker, web) with sample data in a 4-core codespace. The first start takes 10–20 minutes.
Then open the **Web EMS (8443)** port and use quick sign-in with company code `NAH` and user `admin`. Sample data only, never real data.
Details: [.devcontainer/README.md](https://github.com/nahoshi002/EMS-Management/blob/master/.devcontainer/README.md).

### Run the whole system with Docker (no .NET or Node needed)

```bash
git clone <repository-url> EMS && cd EMS && git checkout develop
powershell -ExecutionPolicy Bypass -File deploy/new-env.ps1      # Linux/macOS: bash deploy/new-env.sh
docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env up -d --build
```

Open https://localhost:8443 and use quick sign-in with company code `NAH` and user `admin`. For machine requirements, sample data and
testing from other machines on the LAN, see [deploy/README.md](deploy/README.md).

### Development

Requirements: .NET 10 SDK, Node.js 24, and SQL Server (LocalDB or the `deploy/docker-compose.dev.yml` container).

```bash
dotnet build EMS.sln
dotnet run --project src/Ems.Api          # http://localhost:5080 – API reference at /scalar
dotnet run --project src/Ems.Worker
npm --prefix web install && npm --prefix web run dev      # http://localhost:5173
npm --prefix mobile install && npm --prefix mobile start  # Expo Go on a phone
```

- Set the connection string with `dotnet user-secrets` or the `ConnectionStrings__Ems` environment variable. Never put it in `appsettings.json`.
- In Development the API creates the tables and bootstraps company NAH with an `admin` account.
- Sample data: [tools/dev-seed](tools/dev-seed/README.md).

### Tests

```bash
dotnet test EMS.sln          # unit + architecture; integration tests run when EMS_INTEGRATION_SQL points to a SQL Server
npm --prefix web test        # Vitest
npm --prefix web run e2e     # Playwright (needs the dev API on port 5080)
npm --prefix mobile test     # Jest
```

CI (GitHub Actions) does the following:
1. builds and tests;
2. checks that the web and mobile API types match the OpenAPI document;
3. builds the Docker images.

## Deployment

- **UAT and production**
  - Images are published to GHCR by tag: `develop-<sha>` for UAT, `X.Y.Z` for production.
  - SQL Server runs on its own server. A DBA applies the `deploy/sql` scripts; the API never migrates on its own.
  - TLS terminates at nginx.
  - Guides: [deploy/README.md](deploy/README.md), [deploy/uat/README.md](deploy/uat/README.md), and the full installation guide for
    Ubuntu, Windows and cloud: [docs/guides/22-cai-dat-he-thong.md](docs/guides/22-cai-dat-he-thong.md).
- **Configuration.** [deploy/prod/ems.env.example](deploy/prod/ems.env.example) lists every setting. Many integration settings (SMTP, Zalo,
  SmartCA, Google Maps…) can also be changed on the **System settings** screen.
- **Operations.** [Backup and restore](docs/plan/backup-restore-runbook.md), [operations handbook](docs/guides/21-van-hanh.md).

## Documentation

| Location | Contents |
| --- | --- |
| [docs/source](docs/source/README.md) | Source documents 01–07: business requirements, SRS, data & API architecture, permissions & UI, acceptance, data dictionary, diagrams. **Primary source of truth.** |
| [docs/model](docs/model), [docs/diagrams](docs/diagrams/README.md) | Machine-readable data model (105 entities, 1,302 fields) and 65 Mermaid diagrams |
| [docs/modules](docs/modules/README.md) | Per-module summary: tables, foreign keys, FR/BR, related diagrams |
| [docs/adr](docs/adr/README.md), [docs/decisions](docs/decisions/open-decisions.md) | Architecture decisions; business decisions, both settled and open |
| [docs/plan](docs/plan/roadmap.md) | Roadmap, UAT plan, load test, security review, backup |
| [docs/guides](docs/guides/README.md) | User guides per module (with screenshots), mobile app, operations, installation |
| [AGENTS.md](AGENTS.md) | Mandatory development rules: business rules, security, data, code |

Most project documents are written in Vietnamese, the language of the hospital that uses the system. The application itself is bilingual
(Vietnamese and English, chosen per account; report and export files stay Vietnamese) – see [ADR-0013](docs/adr/0013-multilingual.md).

## Contributing

- Read [AGENTS.md](AGENTS.md) before changing code.
- Never invent business rules: every rule must cite an FR/BR or diagram code.
- No hard deletes of business data, and no secrets in the repository.
- Work on `develop` and use Conventional Commits (`feat(time): …`, `fix(web): …`).
- `Generated/` folders are produced by ModelGen. Change the model or `tools/ModelGen/modelgen.json` and regenerate; never edit them by hand.
- Never run migrations against shared databases. Add a migration and an `--idempotent` script instead.
