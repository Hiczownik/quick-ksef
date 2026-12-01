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

## Invoices copy the seller and the buyer

An invoice stores its own copy of the seller (from the company profile) and the buyer (from the contractor), not a foreign key. An issued invoice must keep showing the data valid on the day it was issued, even if the company moves or the contractor is deleted. The copy is refreshed every time a draft is saved, and frozen when it's issued: what you see in the draft is what gets issued.

## Only drafts can change

`Draft → Issued`. A draft can be edited and deleted; an issued invoice can't (409 `Invoice.NotDraft`). Mistakes will be fixed with correction invoices, as the law requires. The issue date is set to today (Polish calendar day) at the moment of issuing, and the due date can't be before it.

## Gap-free numbering without a counter table

Numbers are `FV/{year}/{month}/{nnn}`, per user, restarting every month. The next number is "highest number this month + 1", computed when issuing:

- **No gaps:** a number exists only once an invoice with it has been saved. A separate counter could be incremented and then the invoice save fail, leaving a gap.
- **No duplicates:** a unique index on `(OwnerId, Number)`. When two invoices are issued at the same moment, both pick the same number; the database rejects the second, and the handler tries again with fresh data (up to 10 times).
- **One draft issued twice at the same moment:** a `rowversion` column makes the second update fail, and on retry the invoice is already issued (409).
- An integration test issues 5 invoices in parallel and checks the numbers are exactly 001–005. With retries turned off, this test fails, so it really exercises the race.

`UniqueConstraintViolationException` is defined in Application and thrown by the DbContext for SQL Server errors 2601/2627, so the use case doesn't depend on SQL Server. The same exception now also turns a race on a duplicate contractor NIP into a 409.

## VAT is calculated per rate, rounded half up

- Line net = quantity × unit net price, rounded to grosze.
- For each VAT rate: VAT = sum of line nets × rate, rounded once. Rounding VAT on every line and adding it up can differ by a few grosze from the per-rate total that the invoice summary must show.
- Rounding is `MidpointRounding.AwayFromZero` (half a grosz rounds up). The .NET default for `Math.Round` is banker's rounding (to even), which would turn 0.125 into 0.12.
- Prices are net. Pricing from gross amounts is a different calculation method and is out of scope.

## No Money type (changed from the plan)

The plan mentioned a `Money` value object. Every amount on an invoice is in the invoice's single currency, so a `Money` type would repeat the same currency in every field and every column. Amounts are `decimal(18,2)` (quantity `decimal(18,6)`), the currency is one column on the invoice, and rounding lives in one place (`Grosz.Round`).

## Invoice rules from the VAT act

- `zw` (exempt) lines require the legal basis of the exemption.
- Payment by transfer requires a bank account in the company profile.
- VAT rates are a small value object (`VatRate`) identified by the codes used on invoices and in KSeF: `23`, `8`, `5`, `0`, `zw`, `np`.

## Lines are an owned collection

Invoice lines are an EF Core owned collection in their own table, always loaded and saved with the invoice (the aggregate). They have a database-generated key, because a saved draft replaces all of its lines. Totals are stored on the invoice so lists and the dashboard can sum them in SQL. Lists are ordered by `CreatedAt`, not by `Id`: SQL Server sorts `uniqueidentifier` in its own byte order, so version 7 GUIDs aren't chronological there.

## PDF with QuestPDF

Invoices are rendered with QuestPDF: layout in C# code (rows, columns, tables), no HTML-to-PDF browser engine to install on the server. The Community license is free for individuals and companies under $1M annual revenue; it's set in code at startup, as the library requires.

- **Polish labels on the document**, although the app's UI is in English: the PDF goes to Polish businesses and their accountants. Amounts use Polish formatting (`1 845,00`).
- It contains the data the VAT act requires (art. 106e): number, issue and sale dates, both parties with NIP, lines with unit, quantity, net price, rate and net value, totals per rate, the amount due and the exemption basis for `zw` lines. "Amount in words" is customary but not required, so it's left out.
- **A draft can be downloaded too**, marked "PROJEKT – NIE JEST FAKTURĄ" (draft, not an invoice), so the user can check it before issuing.
- The PDF is generated on request, not stored. An issued invoice never changes, so the same PDF comes out every time. Storing files can be added if generation becomes slow.
- Tests generate real PDFs and read the text back with PdfPig, so they check the content (numbers, Polish letters, account number) rather than "some bytes came out".

## Errors are `application/problem+json`

A `[Produces("application/json")]` on the base controller forced every error response to `application/json`. It was removed, so errors now use RFC 9457's `application/problem+json`, and file responses like the PDF aren't affected by it.

## Angular: current defaults, no extra state library

Angular 22 with standalone components, signals for state, the new control flow (`@if`, `@for`), `OnPush` change detection and lazy-loaded routes. No NgRx: the shared state is one session (a signal in `AuthService`); page state stays in each page. Reactive Forms for the forms, because field errors from the API have to be put on specific controls, including controls inside lists (invoice lines). Strict TypeScript and strict templates are on.

Services use `async`/`await` (`firstValueFrom`) instead of RxJS pipelines where a request is a single call; RxJS is still used where Angular requires it (the HTTP interceptor).

## Session in the browser

- **Access token only in memory** (a signal), never in `localStorage`/`sessionStorage`, where any injected script could read it. A browser test checks that storage stays empty.
- **Page reload:** at startup the app calls `/api/auth/refresh` once. The HttpOnly refresh cookie restores the session, and the route guards run after that, so a logged-in user isn't sent to the login page.
- **Expired access token:** the interceptor catches a 401, refreshes once, and repeats the request. If the refresh fails, the user goes to the login page. The repeated request isn't retried again, so a 401 can't loop.
- **One refresh at a time:** parallel requests that all get a 401 share one refresh call. The server rotates refresh tokens and treats reuse of an old one as theft (it ends all sessions), so two parallel refreshes would log the user out.
- The token is only sent to our own API (`/api/...`), never to other hosts.
- **`returnUrl` after login** accepts only local paths, so a link like `/login?returnUrl=https://evil.example` can't redirect the user to another site after logging in (open redirect).

## Same origin in development and production

The Angular dev server forwards `/api` to the API (`proxy.conf.json`). In production the API and the app will be served from one domain too. One origin means no CORS configuration and the `SameSite=Strict` cookie is sent normally.

## API errors in forms

`toProblemDetails` reads any HTTP error into one shape, checking the body field by field: errors can also come from a proxy or the network, not only from our API. `applyServerErrors` puts the API's field messages on the matching form controls (`lines[0].name` → `lines.0.name`, `Email` → `email`); messages that match no control are shown above the form. Responses without a body get a readable message (offline, 429 from the rate limiter, 503).

## Validation in the browser mirrors the domain rules

The NIP checksum, the IBAN mod-97 check of a bank account and the postal code format are checked while typing (`shared/forms/polish-validators.ts`), with the same test examples as the backend's unit tests. They only give faster feedback: the API validates everything again and is the source of truth. All validation texts live in one place (`error-message.ts`), so every form says the same thing for the same problem.

## The VAT register lookup only fills in the form

"Fill in from register" (or Enter in the NIP field) calls `/api/contractors/lookup` and fills the form; the user checks the data and saves. The result says whether the business is an active VAT payer, exempt, or has an unusual status, and warns when the register's one-line address couldn't be split into fields. A NIP that isn't in the register isn't an error: the user is asked to type the data by hand.

Errors with a code but no field (409 `Contractor.DuplicateNip`) are mapped to the field they concern, so the message appears under the NIP.

## List search

The contractor search waits 300 ms after the last keystroke before calling the API. Each request gets a number, and a response is only shown if it belongs to the newest request, so a slow response to an older search can't replace the results of a newer one.

## Money in the browser without floating point

The invoice form shows the totals live while the user types. JavaScript numbers are binary floating point: `Math.round(1.005 * 100) / 100` is `1.00`, not `1.01`. The backend uses C# `decimal`, so a float-based preview could differ by a grosz from the invoice the API creates.

So the preview never uses floating point for amounts: what the user typed is parsed into a whole number (`BigInt`) with a known number of decimal places (`shared/money/decimal.ts`), and the calculation repeats the backend's rules exactly (line net rounded half up, VAT once per rate). The frontend tests use the same cases as the backend tests (1.5 × 33.33 = 50.00, 1.005 × 1 = 1.01, per-rate VAT, half-up rounding), and a browser run checked that the live total equals the total the API returned (2 750,48 PLN both).

Numbers are typed the Polish way (`12,50`, `1 234,50`); both `,` and `.` are accepted. The API still validates everything; the preview is only a preview.

## Dates as strings

Invoice dates are calendar days, like `DateOnly` in the API. They stay `"yyyy-MM-dd"` strings in the frontend and are edited with the native `<input type="date">`, which uses exactly that format. A JavaScript `Date` is a moment in time, and `toISOString()` would turn 26 November 00:30 in Warsaw into "2026-11-25". "Today" is computed in the Europe/Warsaw time zone, whatever the user's computer is set to.

## Editing a draft finds the contractor by NIP

An invoice stores a copy of the buyer, not a link to the contractor. When a draft is edited, the contractor is found again by NIP (unique in each user's list). If it was deleted in the meantime, the user is asked to choose the buyer again.

## PDF download through HttpClient

The PDF endpoint needs the access token in the `Authorization` header, and the token is deliberately never in a cookie, so a plain `<a href>` can't download it. The app fetches the PDF as a blob through `HttpClient` (the interceptor adds the token), reads the file name from `Content-Disposition`, and hands it to the browser's download.

## Component tests use Material's test harnesses

Dropdowns (`mat-select`) are operated in tests through `MatSelectHarness`: open, click an option, like a user. The tests don't reach into component internals, so they keep working when the implementation changes.

## KSeF: what the official documentation says (checked 26.11.2026)

Source: the Ministry of Finance's integrator guide, github.com/CIRFMF/ksef-api (API version 2.10.1).

- **Environments:** TEST `https://api-test.ksef.mf.gov.pl/v2`, DEMO (pre-production) and PROD. Only TEST accepts self-signed certificates, and its data is shared between all integrators, so tests must use random NIPs.
- **Authentication** gives a short-lived `accessToken` (JWT) and a `refreshToken` (up to 7 days): challenge → signed XAdES request **or** a KSeF token encrypted with the Ministry's public key (RSA-OAEP, SHA-256) → poll the status → redeem the tokens.
- **Sending an invoice (interactive session):** a new AES-256 key per session, encrypted with the Ministry's public key; the invoice is encrypted with AES-256-CBC (PKCS#7) and sent with SHA-256 hashes of the plain and the encrypted file; closing the session starts the UPO (official confirmation of receipt).
- **Processing is asynchronous:** an invoice is first accepted (status 100), then gets its KSeF number (200) or an error (e.g. 440 duplicate, 450 semantic error). The app has to poll.
- **Duplicates** are detected across the whole system by seller NIP + invoice type + number.
- The withdrawal of `authenticationMethod` announced for 16.11.2026 did not happen; the old status endpoint stays supported until 15.06.2027, its replacement `GET /auth/rev2/{referenceNumber}` exists only on TEST so far.

## FA(3) XML is built by hand and validated against the official schema

`Fa3InvoiceWriter` maps an issued invoice to FA(3) with LINQ to XML. The official XSD files (MIT license, Ministry of Finance) are embedded in the Infrastructure assembly, and **every generated XML is validated before it leaves the app**: an invalid file is a bug in the mapping, so it throws instead of being sent.

- The schema imports its base types from `http://crd.gov.pl/…`; a custom `XmlResolver` serves those files from the embedded copies, so validation never uses the network.
- Validation warnings count as errors. Otherwise an XML in the wrong namespace would be skipped silently instead of failing.
- Tests check the values in the right fields, that two swapped elements are rejected (the validator really checks the structure), and that the Ministry's own sample invoice passes.
- UTF-8 without a byte order mark, amounts with a dot and 2 decimals: KSeF rejects other encodings.

Mapping choices:

| Our rate | `P_12` | Totals |
|---|---|---|
| 23 / 8 / 5 | `23` / `8` / `5` | `P_13_1..3` + `P_14_1..3` |
| 0 | `0 KR` (domestic 0%) | `P_13_6_1` |
| zw | `zw`, with the legal basis in `P_19A` | `P_13_7` |
| np | `np I` (supply outside Poland) | `P_13_8` |

- The sale date (`P_6`) is written only when it differs from the issue date, as the VAT act requires.
- The buyer's `JST` and `GV` flags (local government unit, VAT group member) are required in FA(3); both are "no".
- Not supported yet: `np II` (services under art. 100), reverse charge, mandatory split payment (`P_18A` is always "no"), foreign currencies.

`GET /api/invoices/{id}/xml` returns the XML of an issued invoice, so it can be inspected before the KSeF integration sends it.

## Own thin KSeF client instead of the official library

The Ministry publishes a C# client (CIRFMF/ksef-client-csharp). QuickKsef uses its own small client for the few flows it needs, so every step is visible and explainable: ~10 endpoints, one class per responsibility.

- `KsefApi`: one method per endpoint, HTTP and JSON only; any non-success status becomes a `KsefException` with KSeF's own error body.
- `KsefEncryption`: the Ministry's public keys from `GET /security/public-key-certificates` (cached for an hour, the right key chosen by usage and validity), RSA-OAEP with SHA-256, AES-256-CBC with PKCS#7, SHA-256 hashes. A new AES key for every session, as the documentation recommends.
- `KsefAuthenticator`: challenge → encrypted `{token}|{timestampMs}` → poll the status until 200 → redeem the access token. The access token is cached until a minute before it expires; the cache key contains a hash of the KSeF token, never the token.
- `KsefClient`: one invoice per interactive session (open → send → close). Closing right away starts the UPO; the invoice's status stays available.
- `IKsefClient` lives in Application; `FakeKsefClient` (no network, valid-looking KSeF numbers) is used in tests and whenever `Ksef:Environment` is `Fake`.

Resilience: the standard handler retries only safe methods (GET). A POST like "send invoice" is never repeated automatically: after a timeout it may have arrived, and a second copy would come back as a duplicate (440).

## TEST environment: tokens without a qualified signature

A KSeF token can be generated only after logging in once with a signature. Only TEST accepts self-signed certificates, so on TEST the app can do this itself: it creates a certificate with `serialNumber = TINPL-{nip}` (where KSeF reads the NIP), signs the `AuthTokenRequest` with XAdES-BES (enveloped; signed properties with signing time and certificate digest; pattern from the official client), logs in, generates a token with only `InvoiceWrite` and `InvoiceRead` (least privilege), and waits until it's `Active`. `CreateTestTokenAsync` refuses to run on any other environment.

## KSeF number is a value object with its checksum

`KsefNumber` (e.g. `5265877635-20250826-0100001AF629-AF`) checks the length and the CRC-8 checksum (polynomial 0x07) from the documentation, tested with the official example. Numbers from KSeF are checked before they're stored, and the fake client generates numbers with a valid checksum.

## The live test found a real bug in NIP validation

The end-to-end test against the real TEST environment (opt-in: `KSEF_LIVE_TESTS=1`) generated a random NIP `0702909538` with a correct checksum, and the FA(3) schema rejected it. The schema's pattern `[1-9]((\d[1-9])|([1-9]\d))\d{7}` encodes a rule our `Nip` didn't know: the first three digits are the tax office code, so a NIP never starts with 0 and never has `00` in the 2nd and 3rd digit. `Nip` and the browser validator now check it too, so such a number is rejected when it's typed, not when the invoice is sent.

The live test is skipped in CI: it depends on a shared external service with daily maintenance windows. It runs the whole flow (token, authentication, encrypted send, KSeF number with a valid checksum, UPO signed by the Ministry) in about 6 seconds. Offline tests cover the same flow against a fake server that publishes a test RSA key as "the Ministry's key", so they can decrypt what the client sends and compare it with the original.


## Sending to KSeF runs in background jobs (Hangfire)

"Send to KSeF" only marks the invoice as queued and returns `202 Accepted`; the work happens in background jobs, which are stored in SQL Server and survive a restart:

1. `SendInvoiceToKsefJob`: builds the FA(3) XML, sends it, stores the session and invoice reference numbers, schedules the first status check.
2. `CheckKsefStatusJob`: asks KSeF until the invoice is accepted or rejected, waiting longer each time (1 s, 2 s, 4 s… up to a minute, at most 30 checks).
3. `DownloadKsefUpoJob`: downloads and stores the UPO.

The jobs are use cases in Application behind `IBackgroundJobs`; only Infrastructure knows Hangfire. Hangfire creates its own tables (schema `HangFire`), separately from the EF migrations. Delayed jobs are picked up every second instead of every 15 seconds, so the KSeF number shows up within seconds (about 5 s against the TEST environment).

**Retries follow the safety of the operation:**
- Reading a status or the UPO is safe to repeat: those jobs throw and Hangfire retries them.
- Sending is not: after a timeout the invoice may have arrived, and a second copy would be rejected as a duplicate (440). So the send job doesn't retry; it records `SendFailed` with the reason, and the user can send again.
- Every job first checks the invoice's state and does nothing if it was already handled, so running a job twice is harmless.

Known limitation: if the app crashes after KSeF received the invoice but before the reference numbers were saved, the invoice stays `Sending`. Detecting that would need looking the invoice up in KSeF by its number.

## The KSeF state of an invoice

Separate from Draft/Issued: `NotSent → Sending → Sent → Accepted | Rejected`, plus `SendFailed`.

- `Rejected` is final: KSeF rejects by content or as a duplicate, and the same number can't be sent again. The fix is a correction invoice.
- `SendFailed` means nothing was received, so sending again is allowed.
- The user's action (`QueueForKsef`) returns a `Result`; the transitions made by the jobs throw when called in the wrong state, because that would be a bug, not a user error.
- The KSeF number is checked (CRC-8) before it's stored; the UPO is in its own table, so loading an invoice doesn't load a 5 kB XML too.

## The KSeF token is stored encrypted

A KSeF token lets anyone send invoices in the company's name, so it's encrypted with ASP.NET Core Data Protection (`ISecretProtector`) before it's saved; the database only holds the `CfDJ8…` ciphertext. The Data Protection keys are stored in the same database (`DataProtectionKeys`), so tokens can still be decrypted after a restart or a new deployment.

- A pasted token is checked with KSeF (by logging in) before it's saved, so a wrong token is reported on the form, not when the first invoice fails.
- A token belongs to one NIP: changing the company's NIP disconnects KSeF.
- In production the Data Protection keys themselves should be protected too (e.g. `ProtectKeysWithCertificate`); the database alone holds both the keys and the ciphertext. Noted for the deployment.

## Frontend: following a background job

After "Send to KSeF" the invoice page asks the API again every 2 seconds while the invoice is `Sending`/`Sent` (and until the UPO is stored), then stops; it also stops when the user leaves the page. Simple polling instead of WebSockets/SignalR: the job takes seconds, and only the page that started it is waiting.

## A 160 kB lesson in the initial bundle

Setting a default snackbar duration in `app.config.ts` imported `@angular/material/snack-bar` there, and everything imported in that file is part of the first download, even on the login page: 503 kB instead of 344 kB. A small `Notifier` service used only by the (lazy-loaded) pages moves that code out of the first download. Angular's budget warning (500 kB) caught it.

## Deployment: one container behind FileHolder's Caddy, database in Azure SQL

The server (4 GB RAM) already runs FileHolder, whose Caddy owns ports 80/443. QuickKsef joins FileHolder's Docker network as one container and Caddy gets a second site, `quickksef.fileholder.app`. The API serves the built Angular app itself (static files from `wwwroot`, `index.html` for app routes), so no extra nginx: it uses about 130 MiB. SQL Server doesn't fit next to FileHolder (it wants 2 GB alone, and FileHolder's limits add up to about 2.3 GB), so the database is Azure SQL serverless on the free offer. Details: `docs/deployment.md`.

## The database must be allowed to sleep

The free offer's 100,000 vCore-seconds a month last only if the database pauses when idle. Anything that touches it regularly keeps it awake and uses up the month in days. So in production:

- **Hangfire keeps its queue in memory** (`BackgroundJobs:Storage = InMemory`); its SQL storage polls every second. What must survive a restart is the invoice's KSeF state, which is in the database: `ResumeKsefWorkHandler` re-queues sending, status checks and UPO downloads from those states when the app starts.
- **`/health` doesn't touch the database**; `/health/ready` does. The container's health check and any uptime monitor use `/health`.
- **Startup doesn't wait for the database.** Testing the production image with an unreachable database showed Kestrel listening only after **100 seconds**: Data Protection's startup warm-up read its keys from the database synchronously, with EF's retries. With a sleeping database that would fail the health check and roll every deploy back. The warm-up is removed (keys load on first use, which needs the database anyway), the re-queue waits for `ApplicationStarted`, and now the app listens after 2 seconds. A test checks the warm-up stays removed.

## Bugs found only by running the production image

- **Every JavaScript and CSS file was answered with `index.html`**: the app's catch-all route also matched file paths, and without an explicit `UseRouting()` routing ran before the static files. Development and the tests have no `wwwroot`, so they couldn't see it. Fixed with the `nonfile` route constraint and `UseRouting()` after `UseStaticFiles()`; a test with a stand-in `wwwroot` fails on the old code.
- **The migration bundle couldn't start** on the read-only container filesystem (it unpacks itself into the home directory): `DOTNET_BUNDLE_EXTRACT_BASE_DIR=/tmp`.
- **Angular's critical-CSS inlining** loads the stylesheet with an `onload=""` handler, which the Content Security Policy (`script-src 'self'`) blocks; it's turned off.

## Security headers and the reverse proxy

The app sets `Content-Security-Policy` (only its own scripts; inline styles allowed for Angular Material; Google Fonts), `X-Frame-Options: DENY`, `X-Content-Type-Options`, `Referrer-Policy`. Caddy terminates HTTPS and adds HSTS. `X-Forwarded-For`/`-Proto` are trusted only from Caddy's fixed address, so the per-IP rate limits see real clients and nobody can fake their address.

## Migrations run before the new version starts

`scripts/deploy.ps1` runs the EF Core migration bundle from the new image against the production database, then switches versions and waits for the health check; if the new version isn't healthy, it switches back. Migrations are additive, so the previous version keeps working on the migrated schema. No migrations at application startup (decided in week 1).

## QR verification code (KOD I) on the PDF, from the exact file sent

An invoice sent to KSeF that reaches the buyer another way (a PDF, a printout) must carry the Ministry's QR code (`kody-qr.md`): a link `{qr address}/invoice/{seller NIP}/{issue date DD-MM-RRRR}/{SHA-256 of the invoice file, Base64URL}`, with the KSeF number under the code, or `OFFLINE` while KSeF hasn't given one yet.

- **The hash is of the file sent, so that file is kept** (`KsefInvoiceFiles`, next to the UPO). The XML can't be written again identically: its header holds the time it was made (`DataWytworzeniaFa`), so a new one has a different hash and the Ministry's page says the document doesn't match. Keeping it also fixes the "Download XML" button: for a sent invoice it now gives the buyer the file KSeF has, not a fresh copy that differs from it.
- **Only invoices whose file is in KSeF get a code**: sent (label `OFFLINE`) or accepted (the KSeF number). A rejected invoice isn't in KSeF.
- **Vector QR code** (QRCoder's SVG, drawn by QuestPDF): sharp at any print size. QRCoder 1.8.1 rather than 1.9.0, which was 8 days old.
- The link per environment comes from `KsefOptions.VerificationAddress`; the app shows it as "Check in KSeF" on the invoice page too.

Checked end to end against KSeF TEST: the invoice was accepted, the QR code decoded from the rendered PDF was exactly the link, and the Ministry's page said "Faktura znajduje się w KSeF … Dokument przesłany do KSeF jest zgodny z dokumentem, dla którego wygenerowano link weryfikacyjny: Tak". The tests build the documentation's own example link byte for byte.

## Payments: a date, and "overdue" is computed

The dashboard needs unpaid and overdue invoices, so an issued invoice can be marked paid (with the day the money arrived) or unpaid again.

- **Only the payment date is stored** (`PaidOn`). "Overdue" depends on today, so it's computed: issued, unpaid, and the due date is before today in Poland. A stored flag would need a nightly job to stay true. The rule is in `Invoice.IsOverdue`, repeated as a query for the list filter (`?payment=Overdue`), and in the Angular `paymentStateOf` for the badge.
- **Payment status may change after issuing**, unlike everything else on the invoice: it isn't part of what the invoice says, and it isn't in the FA(3) XML or KSeF.
- A payment date **can be before the issue date** (paid in advance, cash at the counter) but **not in the future**.
- The endpoints return the whole invoice through `GetInvoiceHandler`, so the page keeps its UPO button and KSeF link after the change.

## Dashboard: summed in SQL, a chart without a chart library

The start page shows this month's net sales, unpaid and overdue money (each linking to the invoice list filtered to exactly those invoices), issued invoices not in KSeF, the longest overdue invoices, and net sales per month for the last 12 months. A new user, with nothing to show yet, gets the three first steps instead of a page of zeros.

- **One endpoint, sums in SQL** (`GET /api/dashboard`): the invoice totals are stored columns, so months are a `GROUP BY` on the issue date's year and month, and unpaid/overdue are `COUNT`/`SUM` queries; nothing loads invoices into memory. Months without sales are filled in as zeros, so the chart's months are evenly spaced.
- **PLN only**, the only currency the app issues so far; foreign currencies will need converting at the NBP rate before they can be added up.
- **The chart is twelve HTML columns**, not a chart library (those add 50–200 kB for one bar chart). It follows the usual rules for a single-series bar chart: thin bars (≤ 24 px) rounded at the top only, one hairline baseline, no legend (the title names the series), the theme's primary color (contrast checked against the surface), every column focusable with its numbers on hover and focus, and the same numbers in a "Show as a table" view, so nothing depends on the tooltip or on color.
- **The overdue tile** uses the error color only together with a warning icon and the word "Overdue".
- Checked in a browser with a seeded year of invoices, also at phone width (where adding the Dashboard link had pushed the logout button off the screen; the icon-only nav is now narrower).

## Foreign-currency invoices: NBP rate fixed when issuing

An invoice can be in PLN or any currency of NBP table A (EUR, USD, GBP, CHF and 27 more). The amounts stay in that currency; the VAT act (art. 106e ust. 11) requires the **VAT also in PLN**.

- **Which rate:** art. 31a: the NBP average rate (table A) from the **last business day before** the day the tax is due. For an invoice issued on time that's the sale (delivery) date; when the invoice comes first, the issue date (art. 31a ust. 2). So the rate day is the earlier of the two, and the rate is fetched from NBP's public API when the invoice is **issued**, then stored with it (rate, table number, date). A draft shows "rate fixed when issuing". Special tax points (prepayments, continuous services) aren't supported.
- **NBP API:** `GET exchangerates/rates/a/{code}/{from}/{to}/` for the two weeks before the rate day, take the last rate: weekends and holidays have no table, and a range answers with only the business days. A published rate never changes, so it's cached. If NBP can't be reached the invoice stays a draft (503, "try again"), so a number is never used without its rate.
- **VAT in PLN per VAT rate**, rounded to grosze, then added up, as printed on the invoice. In FA(3): `KodWaluty`, `P_14_xW` after each `P_14_x`, and `KursWaluty` on each line. Checked against KSeF TEST: a EUR invoice with the real NBP rate (4.4802, table 230/A/NBP/2026) was accepted in 3.4 s.
- **PLN equivalents are stored** (`NetTotalPln`, `VatTotalPln`, `GrossTotalPln`; the same as the totals for a PLN invoice), so the dashboard adds up all invoices in PLN in SQL. The migration fills them for existing invoices.
- **Not done:** a bank account per currency (a EUR invoice shows the company's account), and NBP table B currencies.

## Correction invoices: lines before and after, differences in the summary

An issued invoice can't change; mistakes and later changes (discounts, returns) are fixed with a correction invoice (art. 106j). In FA(3) it's `RodzajFaktury` KOR with `DaneFaKorygowanej` (the corrected invoice's issue date, number, and KSeF number or `NrKSeFN` when it was issued outside KSeF).

- **Before and after:** a correction keeps a snapshot of the lines it corrects (`InvoiceLinesBefore`) and its own lines after the correction. In the XML the lines before come first, marked `StanPrzed`, then the lines after; all rows are numbered in one sequence. The summary (`P_13_x`, `P_14_x`) and `P_15` are the differences, negative when the amount goes down. No lines after cancels the invoice ("korekta do zera"). Accepted by KSeF TEST both for an invoice in KSeF (lower price and a removed item) and for a cancelled invoice issued outside KSeF.
- **Chains of corrections:** a new correction starts from the latest issued correction's lines. If another correction was issued after a draft was made, the draft's "before" is out of date, so issuing it is refused (409) instead of producing wrong differences.
- **Own numbering:** `KOR/2026/11/001`, a separate gap-free series per month.
- **KSeF number:** fixed when the correction is issued. While the corrected invoice is on its way into KSeF its number isn't known, so issuing waits (409).
- **What's left out, on purpose:** `TypKorekty` (optional; when a correction takes effect for VAT depends on why it's made, which the seller's accountant decides), corrections of buyer/seller data or dates, corrections of foreign-currency invoices (other rate rules), and payments on corrections (the dashboard counts a correction in the month's sales by its own issue date, but unpaid/overdue stay on the invoice).

## "Try the demo": a private, throwaway account per visitor

A recruiter won't register and set up a company to look at an app. "Try the demo" on the login page creates an account with a year of sample data and logs into it at once.

- **One fresh account per click**, not a shared one: visitors can issue, delete and send to KSeF without seeing each other's changes, and no nightly reset is needed.
- **The sample data is built with the domain's own methods** (`CreateDraft`, `Issue`, `MarkAsPaid`, `CreateCorrectionDraft`), so it obeys every rule real data does: gap-free numbers, VAT rounding, correction differences. Fictional names, random valid NIPs (they must not collide in KSeF TEST, which everyone shares), nothing pre-sent to KSeF: the visitor connects to KSeF TEST in one click and sends an invoice for real.
- **Deleted after 24 hours, when the next demo starts**, not by a timer: an hourly cleanup job would wake the serverless database every hour (see "The database must be allowed to sleep"). The user row is deleted and the database cascades to the company, contractors and invoices; corrections go first, as they reference their invoice with a restricting key.
- **No password**: a demo account is reachable only through the tokens issued when it's created. Its address is in the reserved `.invalid` domain, so it can never receive mail.
- **Limits**: 5 demos per hour per IP and at most 200 active at once (`Demo` and `RateLimiting` settings), so clicks can't fill the database.
- **The app says it's a demo**: the access token carries a `demo_expires` claim, `/api/auth/me` returns it, and a banner shows when the account ends, with a way to create a real one.

## PostgreSQL instead of SQL Server and Azure SQL

The plan was SQL Server locally and Azure SQL's free serverless tier in production. Azure's sign-up kept failing at the card check, also after contacting support, and the app had to go live. So the database moved to **PostgreSQL in its own container on the VPS**, next to the app.

- **Why PostgreSQL rather than SQL Server on the VPS**: SQL Server needs about 2 GB of memory on its own; PostgreSQL runs this app in about 40 MB. It's the same database FileHolder uses on that server, and just as common in Polish job ads.
- **What changed in the code was small**, because EF Core hides the provider: `UseNpgsql`, `bytea` instead of `varbinary(max)`, PostgreSQL's `xmin` system column as the concurrency token instead of `rowversion`, the unique-violation code (`23505` instead of 2601/2627), the filtered index's quoting.
- **Two behaviours that differ, and are now explicit and tested**:
  - *Text comparison is case-sensitive* in PostgreSQL (SQL Server's default collation isn't), so searches compare `lower()` of both sides.
  - *Npgsql stores only UTC instants* and refuses other offsets (KSeF answers in +01:00), so every `DateTimeOffset` goes through a UTC converter. The instant is the same.
- **The migration history started over** (one `InitialCreate`): nothing had been deployed, so there was no data to carry.
- **Its own database container**, not a database in FileHolder's PostgreSQL: the projects deploy, restore and get removed independently, and FileHolder's network can't reach QuickKsef's database.
- **What stayed from the serverless design**, because it's still right: the in-memory Hangfire queue with work resumed from invoice states (no job tables, nothing polling the database every second), `/health` without the database, no database access during startup, demo cleanup without a timer.
- **Backups**: OVHcloud's server backups plus a nightly `pg_dump` kept 14 days (docs/deployment.md).
