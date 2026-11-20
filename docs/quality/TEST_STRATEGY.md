# FanVerse testing strategy

## Goal and current evidence
Choose test depth based on behavior and risk. See dated `docs/architecture/BASELINE.md` for what actually exists; the current Identity model/migration metadata test is not HTTP or real PostgreSQL integration coverage.

## Test layers
- **Domain unit tests:** invariants, bad inputs, status transitions, time and uniqueness rules; no database required.
- **Application tests:** use-case and validation behavior with explicit boundaries.
- **API integration:** real HTTP pipeline/status, DTO validation, response problems, token validation, authentication, roles, ownership and tenant scoping.
- **PostgreSQL integration:** isolated disposable database; migrations, constraints, transactions/concurrency, persistence with real Npgsql. Do not substitute EF InMemory for relational correctness.
- **Contract tests:** OpenAPI route/schema compatibility, error response codes and versioning.
- **Security tests:** cross-tenant/owner privacy, forged IDs/claims, revoked/invalid/expired tokens, duplicate awards and other SRS SEC cases when in scope.

## Test execution
- Name tests descriptively, e.g. `GetProfile_WhenCallerIsAnotherUser_ReturnsForbidden`.
- Include happy path, validation/errors, authorization and regression cases relevant to change. Cover external dependencies and failure modes in appropriate integration tests.
- Ensure isolated fixtures, deterministic time and cleanup. Never point tests at personal or production database.
- Tests run only when supported infrastructure exists. Document NOT RUN with reason instead of claiming success.
- Standard: `dotnet restore FanVerse.slnx`, `dotnet build FanVerse.slnx -c Release --no-restore`, `dotnet test FanVerse.slnx -c Release --no-build`.
- CI also runs whitespace format verification, NuGet audit and secret scanning. Database integration gate is not installed until a test DB and real tests are configured.

## Evidence per feature
Record requirement IDs, tests introduced, commands and output, counts, failures/skips, system dependencies, residual gaps, and reviewer/decision status in the PR or `verification.md`.
