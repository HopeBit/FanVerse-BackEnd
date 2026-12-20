# Engineering decisions and open approvals

Decision entries are intended to preserve deliberate choices and show what is *not* approved. An agent must flag inconsistencies before coding.

## ADR-001 — Backend stack and persistence
**Status:** Working implementation choice; formal tech-lead confirmation not evidenced in the SRS.

**Context:** SRS Annex 17 proposes Node.js/TypeScript + Prisma but explicitly labels it PROPOSED (DEC-03 OPEN). The repository is implemented in .NET 10 with ASP.NET Core, EF Core 10 and PostgreSQL 17.

**Decision:** Continue in current C#/.NET architecture for scoped tasks. Do not migrate language/ORM based on the proposal alone. Ask Tech Lead to record approval and update DEC-03 when available.

## ADR-002 — Sprint 01 development authentication exception
**Status:** PROVISIONAL — Tech Lead direction relayed in chat; **approval evidence: NOT LINKED**. See `docs/architecture/AUTH_APPROVAL_REQUEST.md` for the development exception request and ADR-004 for the product issuer decision.

**Approval record (pending):** reviewer: NOT RECORDED; permalink: NOT RECORDED; scope/expiry: NOT RECORDED. Do not invent or self-approve these fields.

**Context:** FR-IAM-01 normatively asks for OIDC-compliant provider. Sprint task is to demonstrate guest routes and authorization behavior without building an issuer/session product.

**Proposed limited exception:** Validate standards-based JWTs in **Development only** for the agreed demo; no custom production issuer or claim of OIDC compliance. Keep internal user ID distinct from external issuer+subject. Capture the Tech Lead's explicit written confirmation (e.g., approved ClickUp comment or PR decision) before an agent implements auth behavior under this exception. Later provider decision must cover claims, identity linking, token validation, refresh/revocation, and tenancy. If confirmation is missing, draft the auth spec/plan and STOP before changing authentication code.

## ADR-003 — Schema migrations are explicit operations
**Status:** Proposed operating policy; conflicts with the inspected local uncommitted Development startup and needs owner review before a runtime change.

**Proposed decision:** Store reviewed EF migrations in source control and deploy schema separately from the application. Production migrations require backup, impact assessment, rollback/roll-forward plan and approval. Migrator runner **deferred**. In the local uncommitted checkout inspected on 20 November 2026, `Program.cs` invokes `Database.MigrateAsync()` in Development, and Compose selects Development. Verify the live branch before relying on this observation. Preserve that uncommitted code during tooling integration; do not start it to inspect the repository. An owner must decide the development migration policy before changing it.

## ADR-004 — FanVerse-hosted token issuance with OpenIddict

**Status** OpenIddict selected by the developer for the email and password sign-in feature. See the [specification](../../specs/001-auth-foundation/spec.md) and [implementation plan](../../specs/001-auth-foundation/plan.md).

**Context** FanVerse already models ASP.NET Core Identity accounts in PostgreSQL. The first product sign-in uses those accounts. `FR-IAM-01` calls for OIDC sign-in, and the mobile client needs a standard way to obtain a JWT access token for FanVerse API.

**Decision** Host OpenIddict in `FanVerse.Api` for the first release. Identity verifies credentials and OpenIddict issues the access token using Authorization Code with PKCE. The API validates that token and applies its authorization policies. External Google and Microsoft account linking is deferred.

**Consequences** FanVerse operates the issuer and owns its signing and encryption credentials, client registrations, and login protections. OpenIddict provides the protocol framework. The project supplies the login page and connects the protocol to Identity. Production issuer configuration, account provisioning, and tenant role and invite policy remain open.

## ADR-005 — Controllers for FanVerse HTTP endpoints

**Status** Controllers selected by the developer. The developer will register and implement them in `FanVerse.Api`.

**Context** FanVerse needs HTTP handlers for browser authorization and product APIs. The API project started from a Minimal API template. OpenIddict can pass validated authorization requests to an ASP.NET Core MVC controller.

**Decision** Use attribute-routed controllers for FanVerse HTTP actions. Product APIs follow the `/v1` convention and use `[ApiController]`. The authorization controller handles the browser flow at `/connect/authorize`. OpenIddict validates the protocol request before the application handler checks the Identity session.

**Consequences** Keep HTTP request handling and dependency composition in `FanVerse.Api`. Keep application rules in their existing layers. Preserve OpenIddict's token endpoint handling for authorization code exchange.

## ADR-006 — First-party Flutter sessions

**Status** Accepted for implementation as recorded in the [mobile feature approval](../../specs/006-flutter-auth/spec.md#approval-record).

**Decision** Official Flutter forms submit directly to FanVerse over HTTPS. Identity accounts are shared with the web. Mobile access and rotating refresh credentials are opaque and backed by PostgreSQL session state. Profile access uses credential-specific validation and one internal GUID. Account recovery revokes both channels in the password transaction. OpenIddict remains the web issuer under ADR-004. [SRS amendment](../requirements/FanVerse_SRS_FR-IAM-01_amendment.pdf) · [Architecture and trade-offs](../../specs/006-flutter-auth/architecture-review.md#13-proposed-adr-006--first-party-flutter-session-boundary)

**Release gates** Keep issuance disabled until the session lifecycle, staging operations and physical-device acceptance are verified. [Verification checklist](../../specs/006-flutter-auth/verification.md)

**Successor decision** ADR-007 selects unified OpenIddict issuance for Flutter. ADR-006 remains the description of the existing native issuer until the reviewed transition has shipped.

## ADR-007 — Unified OpenIddict issuance for Flutter

**Status** Architecture direction accepted as relayed by the backend developer on 20 December 2026. The backend developer authorized implementation of the reviewed specification. Applies to the authentication portion of SRS DEC-04. Backend verification and remaining release gates are tracked in the [verification record](../../specs/007-mobile-openiddict/verification.md). [Approval and specification](../../specs/007-mobile-openiddict/spec.md#acceptance-and-approval-record) · [Implementation plan](../../specs/007-mobile-openiddict/plan.md).

**Decision** Web sign-in retains Authorization Code + PKCE under ADR-004. Flutter authenticates directly using a restricted first-party extension grant on the same OpenIddict issuer. Both use the same Identity user and stable `sub`/account mapping. Permit the custom grant for the registered mobile client only. Require HTTPS, short access lifetime, rotating refresh tokens with reuse detection, account lockout, rate limiting, safe anomaly logging, and security review. Retire the separate opaque mobile issuer selected by ADR-006 after verified transition. The existing native registration and recovery use cases stay part of the account lifecycle.

**Exception and residual risk** The mobile initial password exchange is an application-specific OAuth extension outside the standard OIDC flow and carries the credential-exposure and MFA limitations explained in RFC 9700 section 2.4. A public mobile client ID is a permission boundary, not proof of a genuine app instance. Document the explicit exception in FR-IAM-01, retain server-side role/tenant checks and distinguish mobile grants from approved web grants using server-owned metadata. [Amendment text](../../specs/007-mobile-openiddict/spec.md#dec-04-and-fr-iam-01-amendment) · [RFC 9700](https://www.rfc-editor.org/rfc/rfc9700.html#section-2.4).

**Transition and release** The proposed contract, client provisioning and acceptance cases are recorded in the feature specification. Preserve independent session families, password reset and revocation across both paths. Retain the existing schema through rollout/rollback. Keep issuance gated until backend, security, integration and device acceptance requirements have been satisfied. Production client identifiers, release operations, and unrelated tenant decisions remain open.

## Open decisions that block production claims
- SRS DEC-03: formal .NET stack approval.
- SRS DEC-04: production issuer configuration and tenant role/invite policy. ADR-004 and ADR-007 record the selected shared-issuer direction; ADR-006 records the current legacy mobile implementation during the transition.
- SRS DEC-07: hosting region, retention and privacy/legal review.
- RPO/RTO, backups/restore test, monitoring and alert thresholds.
- Deployment topology and production secret management.
- Full scope and response/error schema of authenticated endpoints.

Document decisions in PRs; never turn a proposed option into an approved requirement by default.
