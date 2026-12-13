# Jeninnet.CQRS.Sample.MovieManagement

A port of the earlier `GBT.MovieManagement` / `MovieManagementCQRS` sample to the Jeninnet
platform. The domain and user flow stay familiar: manage movies, actors, and languages, browse
posters, and switch the UI language. The implementation uses the current Jeninnet libraries
instead of MediatR, FluentValidation, AutoMapper, Syncfusion, and the old infrastructure stack.

## What changed

| Old sample | This sample |
|---|---|
| MediatR commands/queries/handlers | `Jeninnet.CQRS` `ICommand`/`IQuery`, source-generated `AddCqrs()`, `ICqrsBroker` |
| FluentValidation validators | `Jeninnet.Validation` `Validator<T>` with `AddCqrsValidationBehavior()` |
| AutoMapper profiles | Explicit projection helpers (`MovieProjection`, `ActorProjection`) |
| Syncfusion Blazor UI | Blazor Web App with `Jenin.FontAwesome.Blazor` icons and plain Razor |
| SQL Server + migrations | EF Core SQLite by default; SQL Server when `ConnectionStrings__SqlServer` is set |
| Serilog/Swagger/health-check UI | Built-in OpenAPI, `/health`, and the CQRS health-check registration |
| Duende IdentityServer and JWT setup | Removed from the sample; add host authentication when deploying |
| Custom file helpers | `Jeninnet.FileQuery` scans `wwwroot/posters` and matches file names to movie titles |
| Manual localized strings | `Jeninnet.Localization` JSON providers for English, Arabic, and Dutch |

## Run

```bash
dotnet run --project samples/Jeninnet.CQRS.Sample.MovieManagement --framework net11.0
```

Open:

- `/` — dashboard
- `/movies`, `/actors`, `/languages`, `/posters` — Blazor admin pages
- `/api/movies`, `/api/actors`, `/api/languages`, `/api/posters` — JSON API
- `/openapi/v1.json` — OpenAPI document
- `/health` — health check
- `/culture/en`, `/culture/ar`, `/culture/nl` — switch the UI culture

The default database is `moviemanagement.db` in the project content root (SQLite). To use SQL
Server, set the standard connection string (for example from `.devcontainer/.env`):

```bash
ConnectionStrings__SqlServer="Server=localhost,14330;User Id=sa;Password=...;TrustServerCertificate=True"
```

The sample calls `EnsureCreated` and seeds a small catalogue on first run. It is a sample, not a
production migration strategy; use the EF schema managers in the durability packages for durable
stores.

## Features

- **CQRS:** create/update/soft-delete movies, actors, and languages; localized list/get queries;
  link/unlink actors; set the current language.
- **Validation:** command validators run through the CQRS validation behavior and return
  `ProblemDetails` from the minimal API.
- **Localization:** English, Arabic, and Dutch JSON message files; culture cookie and Blazor UI
  labels.
- **FileQuery:** `/posters` scans image files with the GitIgnore/Glob engine and matches normalized
  file names to localized movie titles.
- **Font Awesome:** navigation, actions, and status icons use `Jenin.FontAwesome.Blazor` in
  webfont mode. The Font Awesome Free CSS, webfonts, and license are self-hosted under
  `wwwroot/fontawesome`, so the UI works offline and does not depend on a CDN.
- **Tests:** `tests/Jeninnet.CQRS.Sample.MovieManagement.Tests` covers creation, validation,
  localization, actors, languages, and poster matching on net10.0 and net11.0.

## Compatibility

This is a preview sample. The repository's pre-1.0 policy applies: there is no source or binary
compatibility guarantee between previews; breaking changes are recorded in the root
[`MIGRATIONS.md`](../../MIGRATIONS.md).
