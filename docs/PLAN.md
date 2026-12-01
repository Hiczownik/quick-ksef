# QuickKsef: project plan

An invoicing app for Polish small businesses, integrated with KSeF (Krajowy System e-Faktur, the national e-invoicing system).

## Stack

| Part | Choice |
|---|---|
| Backend | .NET 10, ASP.NET Core controllers |
| Database | PostgreSQL (Docker locally and in production), EF Core migrations; SQL Server until December 2026 (decisions.md) |
| Auth | ASP.NET Core Identity + JWT (access + refresh token) |
| Background jobs | Hangfire (in-memory queue, work resumed from invoice states) |
| PDF | QuestPDF |
| Frontend | Angular + Angular Material, English UI |
| Tests | xUnit, Testcontainers (PostgreSQL), Angular unit tests, a few Playwright E2E |
| CI/CD | GitHub Actions; deploy to the VPS (app and database) with a script |

## Architecture

Clean Architecture layers, with the Application layer organized by feature.

```
src/
  QuickKsef.Domain/          entities, value objects, business rules (no dependencies)
  QuickKsef.Application/     use cases grouped by feature, interfaces for external services
    Invoices/
    Contractors/
  QuickKsef.Infrastructure/  EF Core, KSeF / NBP / Biała lista clients, PDF, Hangfire
  QuickKsef.Api/             controllers, auth, ProblemDetails
tests/
  QuickKsef.Domain.Tests/
  QuickKsef.Application.Tests/
  QuickKsef.Api.IntegrationTests/
web/                         Angular app
```

## Domain rules

- Invoice lifecycle: `Draft → Issued → SentToKsef → Accepted / Rejected`. Issued invoices are immutable; mistakes are fixed with a correction invoice.
- Numbering is sequential without gaps (`FV/2026/11/001`) and safe under concurrent issuing.
- Money uses `decimal`; the currency is set once per invoice. VAT is calculated per rate and rounded half up to grosze.
- VAT rates: 23, 8, 5, 0, zw (exempt), np (outside Polish VAT).
- Issue date, sale date and payment due date are separate.
- Foreign-currency VAT is converted with the NBP rate from the last business day before the sale date.
- One company per user account.

## Phases

### Week 1: foundation
- [x] Solution structure, shared build settings, CI
- [x] Docker Compose with SQL Server
- [x] EF Core + first migration (Identity schema), Testcontainers integration tests
- [x] Registration and login (Identity + JWT access token, rotating refresh token in HttpOnly cookie)
- [x] Company profile (NIP, address, bank account) with validated value objects
- [x] Contractors, auto-filled from the Biała lista VAT API by NIP

### Week 2: invoices (backend)
- [x] Create, edit draft, issue, list with filters and paging
- [x] Numbering, totals, validation
- [x] PDF generation (QuestPDF)
- [x] Unit and integration tests (Testcontainers)

### Week 3: Angular frontend
- [x] Login and registration, app layout
- [x] Company profile, contractors with VAT register lookup
- [x] Invoice form with dynamic line items and live totals
- [x] Invoice list and detail, issuing, PDF download
- [x] Milestone: works end-to-end
- [ ] Add to CV as "in progress"

### Week 4: KSeF integration
- [x] Check the current official KSeF 2.0 documentation first (CIRFMF/ksef-api, API 2.10.1)
- [x] Generate FA(3) XML, validate against the official XSD
- [x] Own thin KSeF client: authentication with a KSeF token (RSA-OAEP), encrypted session (AES-256-CBC), send, status, UPO
- [x] TEST environment: self-signed XAdES login to create a KSeF token for a random test NIP
- [x] `IKsefClient` with a fake implementation for local work and tests
- [x] Hangfire job sends the invoice and checks its status; store KSeF number and UPO
- [x] UI: connect to KSeF, send an issued invoice, show its KSeF status

### Week 5: finishing
- [x] QR verification code (KOD I) on the PDF of invoices sent to KSeF, required when the invoice reaches the buyer outside KSeF (kody-qr.md)
- [x] Foreign-currency invoices (NBP rates)
- [x] Payments: mark issued invoices paid/unpaid, payment filter and badges (needed by the dashboard)
- [x] Dashboard: revenue per month, unpaid and overdue invoices
- [x] Correction invoices: before/after lines, KOR series, FA(3) KOR accepted by KSeF TEST
- [x] Deployment setup: Docker image, compose behind FileHolder's Caddy, deploy script (docs/deployment.md)
- [x] Database moved to PostgreSQL on the VPS (Azure sign-up kept failing)
- [ ] First deployment to quickksef.fileholder.app (server .env, then deploy.ps1; DNS and Caddy are done)
- [x] README with screenshots and architecture diagram

## Out of scope

Receiving purchase invoices from KSeF, multiple companies per account, JPK reports, payments.
