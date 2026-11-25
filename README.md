# QuickKsef

An invoicing app for Polish small businesses, integrated with **KSeF** (Krajowy System e-Faktur, the national e-invoicing system).

Built with ASP.NET Core, SQL Server and Angular.

> 🚧 Work in progress. See [docs/PLAN.md](docs/PLAN.md) for the roadmap and [docs/decisions.md](docs/decisions.md) for design decisions.

## Running locally

Requirements: .NET 10 SDK, Docker.

```bash
cp .env.example .env          # then set your own SQL Server password
docker compose up -d          # starts SQL Server
dotnet run --project src/QuickKsef.Api
```

Health check: `GET http://localhost:5193/health`

## Tests

```bash
dotnet test
```
