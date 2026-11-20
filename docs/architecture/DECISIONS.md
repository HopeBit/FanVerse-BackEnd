# Engineering decisions and open approvals

Decision entries are intended to preserve deliberate choices and show what is *not* approved. An agent must flag inconsistencies before coding.

## ADR-001 — Backend stack and persistence
**Status:** Working implementation choice; formal tech-lead confirmation not evidenced in the SRS.

**Context:** SRS Annex 17 proposes Node.js/TypeScript + Prisma but explicitly labels it PROPOSED (DEC-03 OPEN). The repository is implemented in .NET 10 with ASP.NET Core, EF Core 10 and PostgreSQL 17.

**Decision:** Continue in current C#/.NET architecture for scoped tasks. Do not migrate language/ORM based on the proposal alone. Ask Tech Lead to record approval and update DEC-03 when available.

## ADR-002 — Sprint 01 development authentication exception
**Status:** PROVISIONAL — Tech Lead direction relayed in chat; **approval evidence: NOT LINKED**. OIDC production decision open (SRS DEC-04). See `docs/architecture/AUTH_APPROVAL_REQUEST.md` for a ready-to-send confirmation request.

**Approval record (pending):** reviewer: NOT RECORDED; permalink: NOT RECORDED; scope/expiry: NOT RECORDED. Do not invent or self-approve these fields.

**Context:** FR-IAM-01 normatively asks for OIDC-compliant provider. Sprint task is to demonstrate guest routes and authorization behavior without building an issuer/session product.

**Proposed limited exception:** Validate standards-based JWTs in **Development only** for the agreed demo; no custom production issuer or claim of OIDC compliance. Keep internal user ID distinct from external issuer+subject. Capture the Tech Lead's explicit written confirmation (e.g., approved ClickUp comment or PR decision) before an agent implements auth behavior under this exception. Later provider decision must cover claims, identity linking, token validation, refresh/revocation, and tenancy. If confirmation is missing, draft the auth spec/plan and STOP before changing authentication code.

## ADR-003 — Schema migrations are explicit operations
**Status:** Proposed operating policy; conflicts with the inspected local uncommitted Development startup and needs owner review before a runtime change.

**Proposed decision:** Store reviewed EF migrations in source control and deploy schema separately from the application. Production migrations require backup, impact assessment, rollback/roll-forward plan and approval. Migrator runner **deferred**. In the local uncommitted checkout inspected on 20 November 2026, `Program.cs` invokes `Database.MigrateAsync()` in Development, and Compose selects Development. Verify the live branch before relying on this observation. Preserve that uncommitted code during tooling integration; do not start it to inspect the repository. An owner must decide the development migration policy before changing it.

## Open decisions that block production claims
- SRS DEC-03: formal .NET stack approval.
- SRS DEC-04: OIDC provider and tenant role/invite policy.
- SRS DEC-07: hosting region, retention and privacy/legal review.
- RPO/RTO, backups/restore test, monitoring and alert thresholds.
- Deployment topology and production secret management.
- Full scope and response/error schema of authenticated endpoints.

Document decisions in PRs; never turn a proposed option into an approved requirement by default.
