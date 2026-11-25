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
