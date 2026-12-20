# FanVerse Infrastructure-specific instructions

Apply root `AGENTS.md` first. These rules supplement it for `src/FanVerse.Infrastructure/`.
- This layer implements EF Core/Npgsql PostgreSQL persistence and ASP.NET Core Identity stores. Keep Domain and Application independent of infrastructure implementations.
- Put feature-specific stores, persistence models, and EF mappings in `Features/<Feature>/`. Keep the shared `ApplicationDbContext` and EF migration chain together under `Persistence/`.
- Treat Identity users, roles, external-provider links, organization membership and tenant constraints as sensitive. No invented production login provider or custom token issuer.
- Migrations are source artifacts; a migration file generated locally does not mean it has been applied. Read `docs/architecture/DECISIONS.md` and the relevant approved spec before schema changes.
- For proposed migrations review Up/Down, constraints, indexes, defaults, nullability, existing data, blocking locks, tenant boundaries, and rollout/rollback. Prefer safe expand/migrate/contract stages for breaking changes.
- STOP before creating/changing schema, running migrations, seeding sensitive accounts, or modifying authorization behavior without human-approved spec/plan evidence and explicit task scope.
- Never run `dotnet ef database update`, `Database.Migrate*`, `docker compose down -v`, or equivalent destructive/side-effecting commands as part of inspection or an ordinary verification pass.
- Use environment configuration for credentials; never log connection strings, raw JWTs, secrets or PII.
