# 02 - Tech Stack and Solution Structure

## Stack (final)
| Layer | Choice | Notes |
|---|---|---|
| Backend | ASP.NET Core Web API, C#, **.NET 9** | Controllers (health stays minimal API) |
| ORM / DB | EF Core 9 (SQL Server provider), SQL Server 2022 | Migrations are the only way to change schema |
| Auth | ASP.NET Core Identity (user store only) + JWT Bearer | `IdentityUserContext<ApplicationUser,int>` (NO Identity role tables; role comes from `Users.Role`) |
| API docs | Built-in OpenAPI + Swashbuckle SwaggerUI (already installed) | Add JWT "Authorize" security scheme via an OpenAPI document transformer |
| Validation | DataAnnotations + explicit checks in services | Return RFC 7807 ProblemDetails |
| Frontend | React + TypeScript + Vite + Tailwind CSS (current stable major) | See docs/06 |
| Frontend libs | react-router, @tanstack/react-query, axios, recharts, react-i18next, react-hook-form + zod, lucide-react, Radix UI primitives (dialog/tabs/dropdown/select) | No heavy UI kit |
| Fonts | `@fontsource/cairo` (installed locally, works offline) | |
| Simulator | C# console app `tools/Vitalink.Simulator` (.NET 9) | docs/07 |
| Tests | xUnit + WebApplicationFactory against `VitalinkDb_Test` on `localhost\SQL2022` | SQL Server features (filtered indexes, composite FKs) must be tested on SQL Server, not SQLite/InMemory |
| AI service | `ai-service/` Python 3.10+ FastAPI host for the team's model (provided, 31 tests; the model itself comes from the AI teammate) | docs/09 |
| Later (optional) | Mosquitto + MQTTnet (Phase 10), Flutter app (not planned) | |

## Target folder structure (repo root = C:\Projects\Vitalink)
```text
Vitalink/
  Vitalink.sln                      (at repo root)
  AGENTS.md
  README.md
  .gitignore
  docs/                             (this kit + PROGRESS.md + generated docs)
  src/
    Vitalink.Domain/                entities, enums, constants (no dependencies)
    Vitalink.Application/           services, DTOs, interfaces, alert/risk logic (-> Domain)
    Vitalink.Infrastructure/        DbContext, EF configurations, migrations, Identity, seeding, background services (-> Application, Domain)
    Vitalink.Api/                   controllers, auth setup, middleware, Program.cs (-> all)
  tools/
    Vitalink.Simulator/             sensor simulator console app
  ai-service/                       PROVIDED by the kit (Python/FastAPI, tested): copy as-is; see docs/09
  tests/
    Vitalink.Tests/                 unit + integration tests
  frontend/                         React app
```
Dependency rule: Domain depends on nothing. Application depends on Domain. Infrastructure depends on Application + Domain. Api depends on everything. Move `Vitalink.Api` into `src/` with `git mv` (keep history); delete the stray auto-generated `Vitalink.Api/Vitalink.Api.sln`.

## Packages
- Infrastructure: Microsoft.EntityFrameworkCore.SqlServer (9.0.x), Microsoft.EntityFrameworkCore.Design (9.0.x), Microsoft.AspNetCore.Identity.EntityFrameworkCore (9.0.x).
- Api: Microsoft.AspNetCore.Authentication.JwtBearer (9.0.x), Microsoft.EntityFrameworkCore.Design (9.0.x, for migrations tooling).
- Install tool: `dotnet tool install --global dotnet-ef --version 9.*`.
- **Compatibility check (mandatory):** `Vitalink.Api.csproj` currently references Microsoft.Data.SqlClient 7.1.2 directly. After adding EF Core 9, run `dotnet list package --include-transitive` and `dotnet build`, then run the app and open `/api/health/db`. If there is a version conflict or runtime error, remove the direct SqlClient reference and let EF Core's own dependency decide, and re-test. Record the outcome in docs/PROGRESS.md. Do not change the .NET version to fix this.
- Convert the temporary `/api/health/db` raw-SqlClient endpoint into `/api/health/ready` using `DbContext.Database.CanConnectAsync()`.

## Configuration
- Dev connection string (appsettings.Development.json, no password because Windows Auth):
  `Server=localhost\\SQL2022;Database=VitalinkDb;Trusted_Connection=True;TrustServerCertificate=True;`
- `dotnet user-secrets` (Api project): `Jwt:Key`, `Ingestion:ApiKey`, `Ai:ApiKey` (also used by ai-service as BACKEND_API_KEY), `Seed:DemoPassword`.
- appsettings sections: `Jwt` (Issuer, Audience, ExpiryMinutes=60), `Cors:AllowedOrigins` (http://localhost:5173), `RiskRules`, `AlertPolicy`, `Devices:OfflineAfterSeconds` (60), `HardwareCommands:ExpirySeconds` (60), `AlertPolicy:Mode` (`AiPrimary`), `AlertPolicy:AiSilenceFallbackSeconds` (60).
- Ports: API http 5039 / https 7254 (existing launchSettings). Frontend dev server 5173 with Vite proxy `/api` -> `https://localhost:7254` (`secure: false`).
- Provide `appsettings.Example.json` and `frontend/.env.example`.

## Conventions
- Enums stored as strings (`HasConversion<string>()`) with CHECK constraints.
- Timestamps UTC (`datetime2`); use `TimeProvider` (inject) instead of `DateTime.UtcNow` in services so tests can control time.
- API JSON: camelCase; enums as strings; ISO-8601 UTC with `Z`.
- Errors: ProblemDetails with an `errorCode` extension (e.g., `ACCESS_DENIED`, `DUPLICATE_EVENT_PAYLOAD_MISMATCH`, `VALIDATION_FAILED`). Never return exception messages or stack traces to clients.
- Pagination envelope: `{ items, page, pageSize, totalCount }`, `pageSize` capped at 100.
- Async everywhere; pass `CancellationToken`.
- One central `IPatientAccessService` decides whether the current user may access a patient (see docs/05). All patient-scoped endpoints must call it. Inaccessible patient -> 404 (do not leak existence).
- Logging: `ILogger`, structured, no health values or names.
- Naming: English for code, DB, API; Arabic only in frontend i18n files and seed display data.
