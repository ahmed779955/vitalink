# VITALINK — remote vital-signs monitoring

A graduation project: a web platform where measuring devices post readings for a patient, the backend
validates and stores them, an AI service scores each reading, and an alert engine opens alerts that
doctors, patients and caregivers see in an Arabic (RTL) web app.

**This is an academic prototype, not a medical product.** All patient data is synthetic, the risk
thresholds are placeholders marked `UNREVIEWED_DEMO`, and the system makes no diagnosis and no accuracy
claim. It is not a medical device and must not be used for real patient care.

## What it does

- Devices (or the included simulator) post readings over `POST /api/measurements` with a machine API key.
  The API normalises units, validates ranges, and deduplicates on an event id, so a retried delivery
  never creates a second reading.
- A separate AI service scores the reading and posts its verdict back to `POST /api/ai/assessments`.
  If the AI service is silent, a rules fallback opens the alert after 60 seconds.
- The alert engine turns a verdict into a single alert with recipients, and closes it again after a run
  of normal readings.
- Three roles see different slices of the same data: doctors (dashboard, patients, alerts, devices),
  patients (own history and alerts) and caregivers/companions (read-only view of one patient, never the
  medical history).

## Stack

| Part | Technology |
| --- | --- |
| API | ASP.NET Core 9 Web API, EF Core 9, SQL Server 2022, ASP.NET Identity + JWT |
| Frontend | React 18, TypeScript (strict), Vite, Tailwind, i18next — Arabic RTL only |
| AI service | Python 3.11+, FastAPI, scikit-learn model card |
| Device simulator | .NET console app, seven scenarios (`normal`, `drift-warning`, `critical-spike`, `flapping`, `offline-replay`, `duplicate-storm`, `bad-data`) |
| Tests | xUnit (API), Vitest + Testing Library (frontend), pytest (AI service) |

The database has 15 tables matching the ERD in `docs/erd/`.

## Layout

```
src/Vitalink.Domain/          entities and enums, no EF dependency
src/Vitalink.Application/     services, interfaces, DTOs
src/Vitalink.Infrastructure/  EF Core, SQL Server, ingestion, alert engine, AI client
src/Vitalink.Api/             controllers, JWT, middleware, rate limiting
tools/Vitalink.Simulator/     device simulator
tests/Vitalink.Tests/         unit + integration tests
frontend/                     React + TypeScript (Arabic RTL)
ai-service/                   FastAPI anomaly-scoring service
docs/                         architecture, API contract, ERD, security checklist, demo script
```

## Running it

Prerequisites: .NET SDK 9, SQL Server 2022 (Developer/Express is enough), Node.js 20+, Python 3.11+ for
the AI service.

1. Build: `dotnet build`.

2. Set the secrets. Nothing sensitive is committed; the API refuses to start without a JWT key. Either
   `dotnet user-secrets` in `src/Vitalink.Api` or environment variables (ASP.NET Core maps `__` to `:`):

   | Setting | Environment variable | What it is |
   | --- | --- | --- |
   | `ConnectionStrings:VitalinkDb` | `ConnectionStrings__VitalinkDb` | SQL Server connection string |
   | `Jwt:Key` | `Jwt__Key` | JWT signing key, 64 random characters |
   | `Ingestion:ApiKey` | `Ingestion__ApiKey` | key devices and the simulator send in `X-Api-Key` |
   | `Ai:ApiKey` | `Ai__ApiKey` | key the AI service uses to post assessments |
   | `Seed:DemoPassword` | `Seed__DemoPassword` | password for the seeded demo accounts |

   ```bash
   cd src/Vitalink.Api
   dotnet user-secrets init
   dotnet user-secrets set "Jwt:Key" "$(openssl rand -hex 32)"
   dotnet user-secrets set "ConnectionStrings:VitalinkDb" "Server=localhost;Database=VitalinkDb;Trusted_Connection=True;TrustServerCertificate=True;"
   dotnet user-secrets set "Ingestion:ApiKey" "$(openssl rand -hex 16)"
   dotnet user-secrets set "Ai:ApiKey" "$(openssl rand -hex 16)"
   dotnet user-secrets set "Seed:DemoPassword" "choose-one"
   ```

3. Database: `dotnet ef database update --project src/Vitalink.Infrastructure --startup-project src/Vitalink.Api`

4. Seed demo data (idempotent, it goes through the same ingestion path as a device):
   `dotnet run --project src/Vitalink.Api -- seed`

5. Run the API: `dotnet run --project src/Vitalink.Api` — https://localhost:7254, Swagger at `/swagger`
   in Development.

6. Run the frontend: `cd frontend && npm install && npm run dev` — http://localhost:5173. Vite proxies
   `/api` to the API; override with `VITE_PROXY_TARGET` or `VITE_API_BASE_URL`.

7. Optional AI service (it calls the backend, not the other way round):
   ```bash
   cd ai-service
   python -m venv .venv && . .venv/bin/activate
   pip install -r requirements.txt
   cp .env.example .env      # set BACKEND_API_KEY to the same value as Ai:ApiKey
   uvicorn app.main:create_app --factory --port 8000 --env-file .env
   ```

8. Simulator:
   ```bash
   dotnet run --project tools/Vitalink.Simulator -- --api https://localhost:7254 --key <Ingestion:ApiKey> --device SIM-001 --scenario critical-spike
   ```

Demo accounts after seeding: `doctor1@vitalink.demo`, `patient1@vitalink.demo`, `caregiver1@vitalink.demo`
(and `doctor2`, `patient2..8`, `caregiver2..3`), password = the `Seed:DemoPassword` you set.

## What is tested and what is not

Run on the delivered source, on Linux:

- `dotnet build` — 0 warnings, 0 errors.
- `dotnet test` — 48 passed, 55 skipped. The skipped tests are the SQL Server integration tests; they
  skip themselves when no server is reachable.
- `frontend`: `npm run build` OK, `npm run lint` 0 errors, `npm test` 16 passed, `npm audit --omit=dev` 0.
- `ai-service`: `pytest` 31 passed.
- The archive was extracted into an empty folder and rebuilt there, so nothing needed is missing.

**Not verified, and not claimed:**

- Anything that needs a real SQL Server 2022: `dotnet ef database update`, `dotnet run -- seed`, and the
  full end-to-end walkthrough (simulator → API → AI service → alert → frontend). Those steps were never
  executed against a live database.
- No deployment, no real device or MQTT integration (the hardware path is designed, the simulator stands
  in for it), no load test and no penetration test.
- The data screens (dashboard, patients, alerts) have no screenshots because they need the API and a
  database running; only the login screen was captured.

## Screenshots

The login screen, Arabic RTL (the rest of the app needs a running API and database, so it is not captured here):

![Login, 768px](docs/screenshots/login-768.png)

![Login, 360px](docs/screenshots/login-360.png)

## Security notes

- No secret is in the repository. Keys come from user-secrets or environment variables; `appsettings.json`
  ships without a connection string or a JWT key.
- Machine endpoints use a shared key compared in constant time and fail closed when the key is unset.
- Patient-scoped reads return 404 rather than 403 for data the caller cannot see, so the API does not
  confirm that a patient exists.
- `docs/SECURITY_CHECKLIST.md` has the full list with the commands used to check it.

## Documentation

The docs are a mix of English and Arabic, because the project is presented in Arabic:

| File | What it covers |
| --- | --- |
| `docs/ARCHITECTURE.md` | component diagram, request flow, alert policy |
| `docs/API.md` | every endpoint and its auth mode |
| `docs/03-database.md`, `docs/erd/` | schema and ERD |
| `docs/SECURITY_CHECKLIST.md` | 28 security items with evidence |
| `docs/KNOWN_LIMITATIONS.md` | what is not built and why |
| `docs/DEMO_SCRIPT.md` | 10-minute demo runbook |
| `docs/01-…` to `docs/09-…` | requirements, stack, database, alert architecture, API contract, frontend spec, AI contract |
| `docs/PROGRESS.md` | build log: what was run, what was not, phase by phase |
| `docs/README.ar.md` | the original Arabic README with step-by-step Windows instructions |

## License

No license is granted. The code is published for viewing; ask the author before reusing it.
