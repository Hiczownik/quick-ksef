# QuickKsef

An invoicing app for Polish small businesses, integrated with **KSeF** (Krajowy System e-Faktur, the national e-invoicing system).

Built with ASP.NET Core, SQL Server and Angular.

> 🚧 Work in progress. See [docs/PLAN.md](docs/PLAN.md) for the roadmap and [docs/decisions.md](docs/decisions.md) for design decisions.

## Running locally

Requirements: .NET 10 SDK, Docker, Node.js 24.

### API

```bash
cp .env.example .env          # then set your own SQL Server password
docker compose up -d          # starts SQL Server

# Store the connection string outside the repo (use the password from .env)
dotnet user-secrets set "ConnectionStrings:Database"   "Server=localhost,1433;Database=QuickKsef;User Id=sa;Password=<your password>;Encrypt=True;TrustServerCertificate=True"   --project src/QuickKsef.Api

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

## Deployment

One Docker image (API + Angular app) behind FileHolder's Caddy, database in Azure SQL (serverless, free tier): see [docs/deployment.md](docs/deployment.md).

## Tests

```bash
dotnet test                   # backend; integration tests start SQL Server in Docker (Testcontainers)
cd web && npm test            # frontend unit tests (Vitest)
```

The end-to-end KSeF test talks to the Ministry of Finance's public TEST environment (random test NIP, self-signed certificate), so it's skipped unless you ask for it:

```bash
KSEF_LIVE_TESTS=1 dotnet test --filter "FullyQualifiedName~KsefLiveTests"
```

`Ksef:Environment` selects the KSeF environment: `Fake` (default, no network), `Test`, `Demo` or `Production`. Development uses `Test`: in the company profile, "Connect to KSeF Test" creates a token automatically (use a random test NIP, the TEST environment is shared).

Background jobs (sending to KSeF, status checks) run with Hangfire in the same SQL Server database; in Development the dashboard is at `https://localhost:7139/hangfire` (local requests only).
