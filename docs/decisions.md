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

## Result type for expected errors

Expected failures (wrong password, duplicate email) are returned as `Result` / `Result<T>` with an `Error` (code, message, type), not thrown as exceptions. Exceptions stay for bugs and infrastructure failures. Controllers turn an `Error` into an RFC 9457 problem details response with a stable `code` field the frontend can rely on.

## JWT access token + refresh token in an HttpOnly cookie

- The **access token** (JWT, 15 minutes) is returned in the response body. The Angular app keeps it in memory, never in `localStorage`, where any XSS could read it.
- The **refresh token** (random 64 bytes, 7 days) is sent only as an `HttpOnly`, `Secure`, `SameSite=Strict` cookie limited to `/api/auth`. JavaScript can't read it, and other sites can't make the browser send it (CSRF).
- Only a **SHA-256 hash** of each refresh token is stored in the database.

## Refresh token rotation with reuse detection

Every refresh issues a new refresh token and revokes the old one. If a revoked token is used again, it was probably stolen, so all sessions of that user are revoked. A `rowversion` column makes two simultaneous refreshes with the same token fail safely: only one wins.

## Secure by default authorization

A fallback policy requires an authenticated user on every endpoint. Public endpoints (register, login, refresh, logout, health) are marked `[AllowAnonymous]` explicitly, so forgetting `[Authorize]` on a new controller can't expose it.

## Login protection

- Same error for unknown email and wrong password, so login doesn't reveal which emails have an account. (Registration does say "email taken"; avoiding that requires email confirmation, which is out of scope.)
- Account lockout for 15 minutes after 5 failed attempts.
- Rate limit of 10 requests per minute per IP on register, login and refresh. Behind a reverse proxy, forwarded headers must be configured so the real client IP is used (deployment task).
- Passwords: at least 10 characters, no special characters required (length matters more than complexity rules).

## Value objects for Polish formats

`Nip`, `BankAccountNumber` and `Address` can only be created through `Create()`, which validates them (NIP checksum, IBAN mod-97 check, postal code `00-000`) and normalizes the input (`526-025-02-74` → `5260250274`). An invalid NIP can't exist anywhere in the domain, so no other code has to check it again. EF Core stores them as plain columns via value converters and a complex type.

Validation collects all field errors at once (`ValidationErrors`) so the form can show every problem in one response, keyed by field name.

## Result type lives in Domain

`Result` and `Error` moved from Application to Domain, because domain objects (value objects, `CompanyDetails`) return them too. Domain still has no dependencies.

## Application uses an IApplicationDbContext instead of repositories

Use cases depend on `IApplicationDbContext`, which exposes `DbSet<T>`s, and Infrastructure's DbContext implements it. EF Core already is a repository and unit of work; wrapping it in custom repositories would add code without adding value, and would hide useful features like `AsNoTracking` and projections. The cost: Application references the EF Core package (but not SQL Server). Integration tests against a real database cover the queries.

## Handlers without MediatR

Each use case is a small `...Handler` class in its feature folder (`Companies/SaveMyCompany.cs`). All handlers are registered automatically by naming convention, and controllers get them through `[FromServices]`.

## One company per user

A unique index on `Companies.OwnerId` enforces it in the database, not only in code. The company is read and written through `/api/company` for the current user only, so one user can never address another user's company. Changing the NIP after invoices exist will be blocked once invoices are added.

## Contractors belong to the user, with a unique NIP per user

A unique index on `(OwnerId, Nip)` stops the same buyer from being added twice; two different users can still have the same contractor. Every query filters by the current user, and another user's contractor returns 404, not 403, so ids of other users' data can't be probed. Only Polish contractors with a NIP for now; foreign buyers can be added later.

Deleting a contractor is allowed. Invoices will keep their own copy of the buyer's data, because an invoice must show the data valid on the day it was issued, not today's.

## Biała lista VAT lookup fills in the form, but doesn't save anything

`GET /api/contractors/lookup?nip=...` asks the Ministry of Finance register (`wl-api.mf.gov.pl`) and returns the name, address and VAT status. The user checks the data and saves it with the normal create endpoint, so the register is a convenience, not a dependency: when it's down, the user types the data by hand.

- **Interface in Application, client in Infrastructure.** `IVatWhiteList` describes what the use case needs; tests replace it with a fake and never call the real API.
- **Caching (12 h, `IMemoryCache`).** The API has a daily request limit per IP address, shared by all users of the server. "Not found" is cached too; failures are not.
- **Per-user rate limit** on the lookup endpoint, so one user can't use up the daily limit for everybody.
- **Resilience** (`Microsoft.Extensions.Http.Resilience`): short timeouts and 2 retries, because a user is waiting for the form. Failures become a `503` with code `VatWhiteList.Unavailable` instead of a `500`.
- **Address parsing.** The register returns one line (`"ŚWIĘTOKRZYSKA 12, 00-916 WARSZAWA"`). It's split at the last comma before the postal code; an unknown format goes into "street" for the user to fix.
- **Polish date.** The `date` parameter uses the Europe/Warsaw calendar day, not the server's UTC day.

## Paging returns the total count

Lists return `{ items, page, pageSize, totalCount }`, which is what an Angular Material paginator needs. Invalid page numbers and sizes are clamped (max 100) instead of rejected.

## Enums as strings in JSON

`JsonStringEnumConverter` makes the API return `"Active"` instead of `0`. Responses are readable, and reordering an enum can't silently change what clients receive.
