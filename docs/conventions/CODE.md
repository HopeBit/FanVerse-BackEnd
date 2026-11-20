# FanVerse backend code conventions (provisional where noted)

These are implementer defaults, not a claim that the current code already satisfies them. Proposed choices require Tech Lead review before expanding architectural commitments.

## HTTP and contracts
- Prefer the **existing Minimal API style** for new endpoints because the current API template uses Minimal APIs. Do not introduce controllers in parallel without an approved reason; if the team adopts controllers, record an ADR and use a consistent project-wide convention.
- Use versioned `/v1` routes for product APIs. Document every new route in OpenAPI with request/response DTOs, authorization, status codes, and error payloads. Never expose EF/Identity entities directly as transport models.
- Prefer `ProblemDetails`/`ValidationProblem` compatible with RFC 7807 (`application/problem+json`) for failures. If a stable machine-readable error code is needed, agree on a consistent extension property and document it. Map malformed/invalid request to 400, unauthenticated to 401, forbidden to 403, tenant-hidden to 404, state conflicts to 409, validation/domain-rule 422 only when contracted, and throttling to 429; do not leak sensitive details.
- Validate at the HTTP/application boundary using a **consistent explicit validation approach**. Start with platform validation and small validators; **do not add FluentValidation or another package** without an explicit team decision and reason. Domain invariants must also be protected inside the domain.

## C# and structure
- File-scoped namespaces, nullable references, descriptive names, async I/O (`Async` suffix), `CancellationToken` propagation, and `DateTimeOffset`/UTC for instants. Avoid blocking `.Result`/`.Wait()`.
- `Domain`: rules/invariants without EF, ASP.NET Core, or transport concerns. `Application`: use cases and interfaces. `Infrastructure`: implementations and EF mappings. `Api`: endpoints and dependency composition. Follow existing patterns; don't add abstraction for its own sake.
- Use DI-managed service lifetimes. Never resolve scoped `DbContext` from a singleton. Avoid embedding business rules in HTTP handlers.
- Use structured logs with request correlation. Do not log raw tokens, passwords, secrets, consent details, or raw PII.

## Persistence and authorization
- Use EF migrations stored in source control and review generated SQL and expected rollback/data effects. Do not add new automatic migration paths; the inspected local WIP's Development startup path conflicts with proposed ADR-003 and awaits a decision. Database changes require integration tests against PostgreSQL, not EF InMemory as a production stand-in.
- The authenticated user identity comes from validated claims; **never trust client-provided user or tenant IDs**. Resolve ownership and active organization membership server-side; deny by default.
- Require regression tests for positive, invalid, unauthenticated, forbidden, wrong-tenant/owner and concurrency paths relevant to the feature.

## Code formatting
- Respect root `.editorconfig`. Use `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` as the initial CI gate; full `dotnet format` may be adopted once existing files are normalized and reviewer-approved. Do not reformat unrelated files in a feature PR.
