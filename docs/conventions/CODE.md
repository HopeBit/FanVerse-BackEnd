# FanVerse backend code conventions (provisional where noted)

These are implementer defaults, not a claim that the current code already satisfies them. Proposed choices require Tech Lead review before expanding architectural commitments.

## HTTP and contracts
- Use attribute-routed controllers for FanVerse HTTP actions as recorded in ADR-005. Product API controllers use `[ApiController]`. Browser-facing OpenIddict protocol actions follow their own paths and response semantics.
- Use versioned `/v1` routes for product APIs. Document every new route in OpenAPI with request/response DTOs, authorization, status codes, and error payloads. Never expose EF/Identity entities directly as transport models.
- Prefer `ProblemDetails`/`ValidationProblem` compatible with RFC 7807 (`application/problem+json`) for failures. If a stable machine-readable error code is needed, agree on a consistent extension property and document it. Map malformed/invalid request to 400, unauthenticated to 401, forbidden to 403, tenant-hidden to 404, state conflicts to 409, validation/domain-rule 422 only when contracted, and throttling to 429; do not leak sensitive details.
- Validate at the HTTP/application boundary using a **consistent explicit validation approach**. Start with platform validation and small validators; **do not add FluentValidation or another package** without an explicit team decision and reason. Domain invariants must also be protected inside the domain.

## C# and structure
- File-scoped namespaces, nullable references, descriptive names, async I/O (`Async` suffix), `CancellationToken` propagation, and `DateTimeOffset`/UTC for instants. Avoid blocking `.Result`/`.Wait()`.
- `Domain`: rules/invariants without EF, ASP.NET Core, or transport concerns. `Application`: use cases and interfaces. `Infrastructure`: implementations and EF mappings. `Api`: endpoints and dependency composition. Follow existing patterns; don't add abstraction for its own sake.
- Use DI-managed service lifetimes. Never resolve scoped `DbContext` from a singleton. Avoid embedding business rules in HTTP handlers.
- Use structured logs with request correlation. Do not log raw tokens, passwords, secrets, consent details, or raw PII.

## Design principles

Apply SOLID to new code and refactoring. Use the smallest design that keeps responsibilities and contracts clear.

- **Single responsibility.** Group code that changes for the same reason. Keep startup wiring, HTTP handling, application rules, and persistence in their respective components.
- **Open/closed.** Extend behavior through existing contracts or configuration where the project has a concrete need for variation. Extract a new extension point when there is a clear use for it.
- **Liskov substitution.** Keep implementations interchangeable under the contract their callers rely on, including validation, failure behavior, and observable side effects.
- **Interface segregation.** Give consumers only the operations they need. Reuse suitable framework contracts and introduce focused interfaces where consumers need an abstraction.
- **Dependency inversion.** Keep application and domain policies independent of HTTP and persistence implementations. Wire implementations to their contracts at the composition root and use constructor injection for dependencies.

Keep `Program.cs` readable as the composition root. Leave host setup, the order of middleware, and route mapping visible there. Group related DI registrations in `Add{Feature}` extension methods when it helps readability. Keep registration methods focused on wiring services. Treat migrations and client provisioning as explicit operations under the project's approved startup and deployment policies. When extracting code, preserve service lifetimes, configuration, and execution order, and verify the refactor with the existing checks.

## Persistence and authorization
- Use EF migrations stored in source control and review generated SQL and expected rollback/data effects. Do not add new automatic migration paths; the inspected local WIP's Development startup path conflicts with proposed ADR-003 and awaits a decision. Database changes require integration tests against PostgreSQL, not EF InMemory as a production stand-in.
- The authenticated user identity comes from validated claims; **never trust client-provided user or tenant IDs**. Resolve ownership and active organization membership server-side; deny by default.
- Require regression tests for positive, invalid, unauthenticated, forbidden, wrong-tenant/owner and concurrency paths relevant to the feature.

## Code formatting
- Respect root `.editorconfig`. Use `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` as the initial CI gate; full `dotnet format` may be adopted once existing files are normalized and reviewer-approved. Do not reformat unrelated files in a feature PR.
