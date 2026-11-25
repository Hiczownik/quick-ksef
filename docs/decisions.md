# Decisions

Short records of why things are the way they are. Newest at the bottom.

## Clean Architecture with feature folders

Layers (Domain, Application, Infrastructure, Api) keep business rules independent of the database and the web framework. Inside the Application layer, code is grouped by feature (`Invoices/IssueInvoice.cs`) rather than by technical type (`Services/`, `Validators/`, `Dtos/`), so one feature lives in one place.

A modular monolith was rejected: the app has one business domain (invoicing), so module boundaries would be artificial.

## Controllers instead of Minimal APIs

Controllers are what most existing ASP.NET Core codebases use, and they group related endpoints naturally.

## SQL Server

Common in Polish corporate .NET projects, and it matches the planned Azure SQL deployment.

## No MediatR

MediatR became a commercial product in 2025. Plain application services are simpler to read and debug, and the app doesn't need in-process messaging.

## Own KSeF client instead of the official library

The app needs only a handful of KSeF endpoints. Writing a thin client keeps the dependency small and makes the authentication, encryption and XAdES signing flow explicit. The official Ministry of Finance library is used as a reference.

## Warnings are errors

`TreatWarningsAsErrors` and the recommended .NET analyzers are on for every project (see `Directory.Build.props`). Underscores in test names are allowed (`.editorconfig`).

## Pinned Microsoft.OpenApi

The `Microsoft.AspNetCore.OpenApi` template package pulled in `Microsoft.OpenApi` 2.0.0, which has a known high-severity vulnerability (GHSA-v5pm-xwqc-g5wc). The API project references a patched version directly.

## Connection string in user-secrets

The local connection string (with the SQL Server password) is stored with `dotnet user-secrets`, outside the repository. In production it comes from an environment variable. The app fails at startup with a clear message if it is missing.

## Identity user lives in Infrastructure

`ApplicationUser` extends ASP.NET Core Identity's `IdentityUser<Guid>`, so it belongs to Infrastructure. The Domain layer will only reference a user by id and stays free of framework dependencies. Keys are `Guid`s, so ids can be created in code before saving and can't be guessed by counting.

## Migrations are applied explicitly

Migrations are not run automatically at app startup: with several app instances, they could run at the same time, and a failed migration would stop the app from starting. Locally they're applied with `dotnet ef database update`; for deployment a migration bundle will run as a separate step. Integration tests apply them to their own database.

## Integration tests use a real SQL Server (Testcontainers)

Tests start a throwaway SQL Server container instead of using an in-memory database, so they catch real SQL behavior (constraints, transactions, translation of LINQ to SQL). A schema test fails if the model changed without a new migration.

## Pinned System.Security.Cryptography.Pkcs

`Microsoft.Data.SqlClient` (via EF Core SQL Server) pulled in `System.Security.Cryptography.Pkcs` 9.0.4, which has known vulnerabilities (GHSA-846f-f764-76mx, GHSA-2fmv-rv2c-59x7). Infrastructure references a patched version directly.

## Retry on transient database errors

`EnableRetryOnFailure` retries short-lived connection errors. It matters for the planned Azure SQL serverless database, which pauses when idle and takes a moment to wake up.
