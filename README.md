# FanVerse backend

.NET 10 API using ASP.NET Core Identity, OpenIddict, and PostgreSQL. The backend supports email-first registration, password recovery, browser sign-in, token renewal, app and browser sign-out, and the current account's profile. [API guide](docs/api/sprint-01.md) · [OpenAPI v1](docs/api/auth-v1.openapi.yaml) · [Staging runbook](docs/setup/AUTH_STAGING.md)

## Find a feature

| Feature | API | Application and persistence | Tests |
| --- | --- | --- | --- |
| Authentication | [Browser, mobile, registration and recovery](src/FanVerse.Api/Features/Authentication) | [Mobile session contracts](src/FanVerse.Application/Features/Authentication/Mobile/Sessions) · [Authentication stores](src/FanVerse.Infrastructure/Features/Authentication) | [Authentication tests](tests/FanVerse.IntegrationTests/Features/Authentication) |
| Profiles | [Profile endpoints and DTOs](src/FanVerse.Api/Features/Profiles) | [Profile rules and contracts](src/FanVerse.Application/Features/Profiles) · [EF profile store](src/FanVerse.Infrastructure/Features/Profiles) | [Profile tests](tests/FanVerse.IntegrationTests/Features/Profiles) |

Use [the feature ownership conventions](docs/conventions/CODE.md#feature-structure-and-ownership) when adding a slice. The shared [EF context and migrations](src/FanVerse.Infrastructure/Persistence) and [HTTPS test fixtures](tests/FanVerse.IntegrationTests/Fixtures) have their own folders.

## Run locally with Docker

1. Copy `.env.example` to `.env` and set a local `POSTGRES_PASSWORD`.
2. Start Docker Desktop.
3. Run `docker compose up --build` from the repository root when applying the Development migration is intended.

The API listens on `http://localhost:8080`. PostgreSQL is available to the host on `localhost:5433`. On startup in Development, the API applies the included Entity Framework Core migration. The OpenAPI document is at `http://localhost:8080/openapi/v1.json`.

The Development migration-at-startup behavior remains an open operating decision under [ADR-003](docs/architecture/DECISIONS.md#adr-003--schema-migrations-are-explicit-operations). Use the HTTPS launch profile for the sign-in and token examples in the API reference.

To run the API outside Docker, provide `ConnectionStrings__DefaultConnection` as an environment variable and run `dotnet run --project src/FanVerse.Api`. For example, the connection string should point to `localhost:5433` when using the database from Compose. Development startup still requires a reachable PostgreSQL server.

## Verify

Run `dotnet test FanVerse.slnx` to build and test the solution. Set `FANVERSE_AUTH_TEST_CONNECTION` to a disposable PostgreSQL server to run the HTTPS authentication and profile integration tests. Backend CI provisions a PostgreSQL service and publishes the API contract and TRX report when the job passes. [Integration test evidence](specs/004-account-lifecycle/verification.md)

## Development workflow

Read [AGENTS.md](AGENTS.md) for repository guidance and [the verified baseline](docs/architecture/BASELINE.md) for the inspected local state. The supplied draft SRS is indexed in [traceability](docs/requirements/TRACEABILITY.md); confirm exact wording in the PDF and record approvals separately. For a feature, use the proportional [Codex workflow](docs/workflows/CODEX.md) and [spec templates](docs/templates/spec.md) to connect requirement IDs, acceptance criteria, plans, tests and verification evidence. High-risk authentication, authorization, migration and privacy work needs a human-approved spec and plan before runtime implementation.

Run `powershell -ExecutionPolicy Bypass -File scripts/verify.ps1` on Windows or `bash scripts/verify.sh` with Bash for local restore, build, tests, formatting, dependency audit and whitespace checks. [CI](.github/workflows/ci.yml) adds a checked-out-file secret scan. The [cloud setup guide](docs/setup/CODEX_CLOUD.md) describes its optional environment script and missing-service assumptions; a cloud checkout does not inherit local uncommitted files or PostgreSQL.
