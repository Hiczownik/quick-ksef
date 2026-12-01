# QuickKsef

[![CI](https://github.com/Hiczownik/quick-ksef/actions/workflows/ci.yml/badge.svg)](https://github.com/Hiczownik/quick-ksef/actions/workflows/ci.yml)

**Invoicing for Polish small businesses, connected to KSeF**, the national e-invoicing system that becomes mandatory in 2026. Create an invoice, send it to KSeF with one click, and get back the official KSeF number, the signed receipt (UPO) and a PDF with the Ministry's QR verification code.

Built with **.NET 10 (ASP.NET Core, EF Core, PostgreSQL)** and **Angular 22**. Tested against the Ministry of Finance's real KSeF TEST environment.

**Live demo: [quickksef.fileholder.app](https://quickksef.fileholder.app)**. Click *Try the demo* on the login page: a private account with a year of sample invoices opens at once, no sign-up. Connect it to the KSeF TEST environment in *Company* and send an invoice for real. Demo accounts are deleted after 24 hours.

![Dashboard: this month's sales, unpaid and overdue invoices, net sales per month](docs/images/dashboard.png)

## What it does

- **Invoices** with gap-free monthly numbering, VAT per rate rounded as the VAT act requires, and amounts calculated exactly (decimals on the server, BigInt in the browser, never floating point).
- **KSeF 2.0**: invoices are written as FA(3) XML (validated against the official schema), encrypted and sent in the background; the app follows them until KSeF accepts or rejects them, then downloads the UPO.
- **PDF** with the KSeF QR verification code (KOD I): scanning it opens the Ministry's page, which confirms the invoice is in KSeF.
- **Contractors** filled in from the VAT white list by NIP.
- **Foreign currencies** with the NBP exchange rate the law requires, fixed when the invoice is issued; the VAT is also shown in PLN.
- **Corrections** (faktura korygująca): items before and after, differences, their own KOR series; accepted by KSeF too.
- **Payments and a dashboard**: mark invoices paid, see what's overdue, sales per month.
- **Try the demo**: one click on the login page opens a private account with a year of sample invoices (deleted after 24 hours), no sign-up needed.

| Invoice in KSeF | PDF with the QR code |
|---|---|
| ![Invoice page: accepted by KSeF, KSeF number, UPO, payment](docs/images/invoice-ksef.png) | ![PDF: invoice with the KSeF QR verification code](docs/images/invoice-pdf.png) |
| **New invoice** (totals update as you type) | **Correction** (before, after, difference) |
| ![Invoice form](docs/images/invoice-form.png) | ![Correction invoice](docs/images/correction.png) |

More: [the invoice list](docs/images/invoices.png) and [the dashboard on a phone](docs/images/dashboard-phone.png).

## Architecture

```mermaid
flowchart LR
    browser["Angular 22 app<br/>standalone, signals, zoneless"]

    subgraph container["One Docker container"]
        api["ASP.NET Core API<br/>controllers → handlers → domain"]
        jobs["Hangfire jobs<br/>send · check status · get UPO"]
    end

    db[("PostgreSQL 17")]
    ksef["KSeF 2.0 API<br/>Ministry of Finance"]
    nbp["NBP API<br/>exchange rates"]
    wl["VAT white list<br/>company data by NIP"]

    browser -- "JWT + refresh cookie" --> api
    api --> db
    api -- "queue" --> jobs
    jobs --> db
    jobs -- "encrypted session" --> ksef
    api --> nbp
    api --> wl
```

- **Clean Architecture with feature folders**: `Domain` (invoices, VAT, KSeF number, corrections; no dependencies) ← `Application` (one handler per use case, `Result` instead of exceptions for expected failures) ← `Infrastructure` (EF Core, KSeF client, PDF, NBP, white list) ← `Api` (thin controllers, RFC 9457 problem details).
- **One container in production**: the API also serves the built Angular app, behind a Caddy reverse proxy that terminates HTTPS. Details in [docs/deployment.md](docs/deployment.md).

### Sending an invoice to KSeF

```mermaid
sequenceDiagram
    actor User
    participant API
    participant Job as Background job
    participant KSeF

    User->>API: Send to KSeF
    API-->>User: 202 Accepted (status: Sending)
    Job->>KSeF: challenge → token encrypted with RSA-OAEP → access token
    Job->>KSeF: open a session (AES-256 key, encrypted with KSeF's public key)
    Job->>KSeF: FA(3) XML, AES-encrypted, with SHA-256 hashes
    Job->>Job: keep the exact XML sent (the QR code hashes it)
    loop until processed (backoff)
        Job->>KSeF: status?
    end
    Job->>KSeF: get the UPO (signed receipt)
    User->>API: invoice page polls → Accepted, KSeF number, UPO
```

The KSeF client is written from the API specification, not taken from a library, so every step is visible and tested: the encryption against a fake KSeF server that decrypts like the real one, and the whole flow against the real TEST environment (`KsefLiveTests`).

## Decisions worth a look

Each is explained in [docs/decisions.md](docs/decisions.md), with the reason and the alternatives:

- **Why the sent XML is stored**: the FA(3) file holds the time it was made, so it can't be written again identically, and the QR code needs the hash of the exact file KSeF has.
- **Gap-free numbering under concurrency**: no counter; the next number is "highest this month + 1", guarded by a unique index and a retry.
- **The NBP rate rule** (art. 31a): the last business day before the sale date, or the issue date when the invoice comes first, fetched once when issuing.
- **Corrections** as before/after lines with differences, and why a correction drafted before another one was issued can't be issued.
- **"Overdue" is computed, not stored**: it depends on today.
- **A job queue that survives restarts without job tables**: Hangfire keeps its queue in memory, and at startup the app re-queues KSeF work from the invoices' states in the database.
- **Bugs found only by running the production image**, and the tests that now guard them.

## Tech stack

| | |
|---|---|
| Backend | C# 14, .NET 10, ASP.NET Core, EF Core 10, PostgreSQL (Npgsql), Hangfire, QuestPDF, QRCoder, ASP.NET Core Identity + JWT |
| Frontend | Angular 22 (standalone components, signals, zoneless), Angular Material, TypeScript strict mode |
| Tests | xUnit, Testcontainers (real PostgreSQL), PdfPig, Vitest, Angular component harnesses |
| Integrations | KSeF 2.0 (FA(3), XAdES for the TEST environment, AES/RSA), NBP exchange rates, VAT white list |
| DevOps | Docker, Docker Compose, GitHub Actions, Caddy, Linux VPS |

## Running locally

Requirements: .NET 10 SDK, Docker, Node.js 24.

### API

```bash
cp .env.example .env          # then set your own database password
docker compose up -d          # starts PostgreSQL

# Store the connection string outside the repo (use the password from .env)
dotnet user-secrets set "ConnectionStrings:Database"   "Host=localhost;Port=5432;Database=quickksef;Username=quickksef;Password=<your password>"   --project src/QuickKsef.Api

# JWT signing key (any random string of at least 32 characters)
dotnet user-secrets set "Jwt:SigningKey" "<random string>" --project src/QuickKsef.Api

dotnet tool restore           # installs dotnet-ef
dotnet ef database update --project src/QuickKsef.Infrastructure --startup-project src/QuickKsef.Api

dotnet run --project src/QuickKsef.Api --launch-profile https
```

Health check: `GET https://localhost:7139/health`

### Web app

```bash
cd web
npm install
npm start                     # http://localhost:4200
```

The dev server forwards `/api` to the API at `https://localhost:7139` (`web/proxy.conf.json`), so the browser sees one origin: no CORS setup, and the `SameSite=Strict` refresh cookie works.

### KSeF

`Ksef:Environment` selects the KSeF environment: `Fake` (default, no network), `Test`, `Demo` or `Production`. Development uses `Test`: in the company profile, "Connect to KSeF Test" creates a token automatically (use a random test NIP: the TEST environment is shared and public).

Background jobs (sending to KSeF, status checks) run with Hangfire; in Development the dashboard is at `https://localhost:7139/hangfire` (local requests only).

## Tests

```bash
dotnet test                   # 276 backend tests; integration tests start PostgreSQL in Docker (Testcontainers)
cd web && npm test            # 175 frontend tests (Vitest)
```

Every FA(3) XML the app writes is validated against the official schema, including in the tests; the official sample invoice from the Ministry is checked too. The end-to-end KSeF test talks to the real TEST environment (random test NIP, self-signed certificate), so it's skipped unless you ask for it:

```bash
KSEF_LIVE_TESTS=1 dotnet test --filter "FullyQualifiedName~KsefLiveTests"
```

## Deployment

Two containers (the app, which also serves the Angular app, and PostgreSQL) behind a Caddy reverse proxy on a Linux VPS, deployed with a script that migrates the database and rolls back by itself if the new version isn't healthy: [docs/deployment.md](docs/deployment.md).

## Documentation

- [docs/decisions.md](docs/decisions.md): design decisions, each with its reason
- [docs/PLAN.md](docs/PLAN.md): the plan the project was built to
- [docs/deployment.md](docs/deployment.md): production setup and operations

## License

[MIT](LICENSE)
