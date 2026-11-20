# Implementation baseline — verified 20 November 2026

This is a dated observation of the local checkout, not proof of the state of a future branch or cloud checkout. Refresh it from Git, source and test output before using it for a feature decision. No database migration or application startup was performed for this inspection.

## Repository and toolchain

- Local branch: `main` at `736e175` (`chore: initialize backend solution and project structure`). `origin` points to `github.com/HopeBit/FanVerse-BackEnd.git`; local tracking reports `origin/main: gone`. Remote contents, permissions and Codex Cloud access were not verified.
- The checkout was already dirty before this tooling integration: API and Infrastructure project/Program edits; the removed Infrastructure template class; untracked Docker Compose, Dockerfile, environment example, Identity classes, DbContext and `InitialIdentity` migration; and a replaced template test. The existing `README.md` was also untracked. Preserve and review this work separately from tooling.
- `FanVerse.slnx` lists five .NET 10 projects: Api, Application, Domain, Infrastructure and IntegrationTests. Local SDK: `10.0.404`. API references `Microsoft.AspNetCore.OpenApi` 10.0.15 and EF Design 10.0.14. Infrastructure references Identity EF 10.0.14 and Npgsql EF 10.0.3.
- `dotnet restore FanVerse.slnx` passed before kit integration. A pre-integration `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` failed on one extra space in `Program.cs` near the weather forecast mapping; that single space was fixed without changing behavior. Post-integration `scripts/verify.ps1` and `scripts/verify.sh` passed locally: Release build, one model/migration metadata test, whitespace format, NuGet vulnerability report and Git diff checks. `dotnet tool restore`, the pinned `dotnet-ef` version check, `CI=true dotnet restore FanVerse.slnx`, `docker compose config --quiet` and Bash syntax checks passed. NuGet reported no known vulnerable packages for the five projects from the available source. Hosted CI, Trivy, Docker startup and real DB tests were **NOT RUN**.

## Implemented foundation and limits

- `Program.cs` registers Npgsql `ApplicationDbContext`, IdentityCore users, roles and EF stores. It exposes the template `/weatherforecast` endpoint and development OpenAPI document. No registration, sign-in, OIDC, JWT validation, protected product endpoint, role policy or organization isolation has been implemented.
- `ApplicationUser` inherits `IdentityUser<Guid>` and `ApplicationDbContext` inherits `IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>`. The source tree contains the `20261119195335_InitialIdentity` migration and snapshot. A metadata/model test checks the migration name and model without connecting to PostgreSQL. It does not demonstrate that the migration was applied or works against a real database.
- **Existing behavior conflict:** `Program.cs` calls `Database.MigrateAsync()` during Development startup. `compose.yaml` sets `ASPNETCORE_ENVIRONMENT=Development`. Therefore starting the API through Compose can apply the migration. This integration does not run the API or change that uncommitted behavior. ADR-003 proposes explicit migrations; review and approve the intended development and production policy before changing runtime code. Do not use `docker compose up` as an inspection command.
- `compose.yaml` defines PostgreSQL 17 Alpine and the API with loopback host mappings 5433 and 8080, a DB health check and a named volume. `docker compose config --quiet` passed. The Docker daemon was unavailable during inspection, so image build, container startup, schema state and HTTP behavior were **NOT RUN / NOT VERIFIED**.
- `.env` exists locally and is ignored by `.gitignore`; its values were not read or printed. Configuration requires `ConnectionStrings__DefaultConnection` at runtime. No real PostgreSQL integration or secret scanner result is established by the model test.

## Decisions and production gaps

- The supplied SRS is a draft with conflicting v1.0/v2.0 labels. Its proposed Node/Prisma stack and OIDC provider choice are not approvals to replace the current .NET implementation or add authentication behavior.
- ADR-002's development JWT exception has no linked human approval. ADR-003 conflicts with current Development startup behavior. Record decisions with an owner and reference before high-risk changes.
- Production readiness is open: approved identity/authorization and tenant design, controlled migration deployment and rollback, real database/API/security tests, hosting and secret management, TLS, monitoring, backup/restore, privacy/retention, and release controls.
