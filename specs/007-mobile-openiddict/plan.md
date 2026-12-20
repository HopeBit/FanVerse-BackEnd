# Unified OpenIddict issuance for Flutter — implementation plan

**Status** Plan presented and work authorized by the backend developer on 2026-12-20. The Tech Lead's message supplied by the backend developer selects Authorization Code + PKCE for web, a first-party Custom Grant for Flutter, a shared issuer, and retirement of the previous mobile session issuer. Phase 0 documents are prepared. Review the [detailed feature specification](spec.md) and [DEC-04 exception](../../docs/architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter) before runtime changes. Runtime acceptance checks remain pending; this document records the plan and documentation progress, with actual outcomes in [verification](verification.md).

## Goal and scope

Flutter keeps its native login, registration, recovery and logout experience. ASP.NET Core Identity verifies credentials and manages the existing accounts. OpenIddict issues access and refresh tokens for web and mobile using the same issuer, resource audience and stable user identity. Each device login has its own authorization and token family. Preserve web login, PKCE, cookie handling, web logout, profile contracts and existing organization restrictions. Keep native registration and recovery APIs because they implement account management use cases. Remove the previous mobile session issuer in a controlled cutover after the new path passes verification.

Requirements: FR-IAM-01 and DEC-04 (document the nonstandard mobile flow), FR-IAM-03 (role and tenant isolation), FR-IAM-04 (profile ownership), NFR-03 (secure transport and credentials), NFR-16 (release controls), SEC-09 (revocation), SEC-10 (sensitive information). The previous [Flutter specification](../006-flutter-auth/spec.md) and ADR-006 describe a separate opaque-token issuer, so record the superseding DEC-04 decision and FR-IAM-01 amendment while preserving the earlier decision history. See [traceability](../../docs/requirements/TRACEABILITY.md) and [architectural decisions](../../docs/architecture/DECISIONS.md).

## Inspected code and impact

| Existing component | Work needed |
| --- | --- |
| `Browser/OpenIddict/OpenIddictServiceCollectionExtensions.cs` | Add the custom flow and mobile handler to the existing issuer. Existing access lifetime is 15 minutes, refresh lifetime is 14 days, sliding expiry is disabled, and refresh reuse leeway is null. Keep authorization-entry validation and endpoint/grant permissions. |
| `Browser/OpenIddict/AuthorizationController.cs` | Extract shared principal creation from the current browser handler. It currently uses the Identity user GUID as `sub`, a private security stamp and resource `fanverse-api`. Maintain permitted web scopes and existing PKCE behavior. |
| `Browser/OpenIddict/AttachAccountAuthorization.cs` and `Infrastructure/Features/Authentication/AccountSessions/AccountSessionStore.cs` | The custom transaction-protected authorization creation currently applies only to code issuance at the authorization endpoint. Extend it to initial mobile sign-in; ensure password reset and sign-in cannot create surviving stale authorizations. |
| `Browser/OpenIddict/ValidateGrantAccount.cs` | Currently checks code and refresh exchanges. Add mobile-specific eligibility on refresh while preserving stamp checks, authorization existence and web semantics. Initial mobile credential verification belongs in the new initial-grant handler. |
| `Browser/Sessions/RefreshTokenRedemption.cs`, `SessionRevocation.cs`, and `RefreshTokenStore.cs` | Reuse the existing rotation, client presenter checks, atomic redemption and authorization revocation paths. Verify custom-grant authorizations use the same protections and have independent session families. |
| `Mobile/Sessions/MobileSessionController.cs`, `MobileSessionStore.cs`, `MobileLoginRateLimiter.cs`, `MobilePasswordWork` | Extract or reuse input validation, account eligibility, password verification, enumeration resistance, lockout and throttling. The legacy store currently issues opaque credentials. Separate verification from issuance and retain lockout updates. |
| `Mobile/MobileAuthServiceCollectionExtensions.cs` and `MobileSessionAuthentication.cs` | Profile authentication currently selects between opaque mobile credentials and OpenIddict tokens. Keep dual validation during coexistence and simplify after cutover. |
| `Mobile/Sessions/MobileAccountSessionController.cs` | Existing logout-all requires a mobile bearer and current password. Extend to validated mobile OpenIddict sessions and preserve account-wide revocation semantics. |
| `Organizations/Authorization/OrganizationAuthorizationExtensions.cs` | The existing staff-web policy only requires the OpenIddict validation scheme. Add an explicit trusted web-client/authorization requirement before mobile tokens are issued. Continue database-backed membership/role checks. |
| `Mobile/Accounts/MobileAccountController.cs`, `MobileAccountLinkController.cs` and account recovery/registration services | Preserve existing native signup, email verification, password reset and app-link contracts. Separate account operation configuration from legacy issuer switches. Re-test successful signup/reset followed by mobile-grant sign-in. |

Paths in the first column are relative to `src/FanVerse.Api/Features/Authentication` unless a different project or feature is indicated. Actual files and namespaces will follow the repository's feature conventions.

## Proposed Flutter contract (pending verification)

| Item | Proposed value |
| --- | --- |
| Issuer | Existing configured absolute HTTPS `Auth:Issuer` |
| Token endpoint | `POST /connect/token` |
| Encoding | `application/x-www-form-urlencoded` |
| Client ID | `fanverse-mobile` (registered public native application) |
| Grant type | `urn:fanverse:grant-type:mobile-login` |
| Login fields | `client_id`, `grant_type`, `email`, `password`, `scope` |
| Scope | `offline_access` to obtain a refresh token; no OIDC ID-token contract for initial mobile grant. `fanverse-api` is the configured API resource/audience. |
| Success | `200` with `access_token`, `token_type`, `expires_in`, and `refresh_token` when granted; use actual OpenIddict serialization. |
| Refresh | `POST /connect/token` with `grant_type=refresh_token`, `client_id=fanverse-mobile`, `refresh_token`; scope can be omitted to preserve originally granted scopes. |
| Current-device logout | `POST /connect/revoke` with `client_id`, `token` (refresh token), `token_type_hint=refresh_token` |
| Logout-all | Existing `POST /v1/auth/sessions/revoke-all` protected by a valid mobile bearer and current password |
| Profile | Existing `GET/PATCH /v1/me`, `Authorization: Bearer <access_token>` |
| Errors | Consistent OAuth error responses for wrong credentials, disallowed client/grant/scope, malformed requests and invalid refresh; throttling returns 429 with Retry-After. Confirm actual OpenIddict error mappings, no-store headers, dependency-failure handling and Flutter behavior in integration tests. |

The official app is a public client. A client identifier can be copied by another application. Restrict the registered application's grant, endpoint and scope permissions and validate the presenter on refresh/revocation. App-instance attestation or proof-of-possession would require a separately designed trust mechanism. The direct password exchange has the credential-exposure and multi-factor limitations described by RFC 9700 section 2.4 even when implemented as an extension grant. Document the residual risk in DEC-04 and the plan for MFA/passkeys or a supported identity integration. Keep the credential exchange an explicit first-party exception with least privilege.

## Phase 0 — Decision, contract and independent case inventory

- [x] Prepare the [feature specification](spec.md) and record the Tech Lead's decision, source/reference and exact exception. Link ADR-006/DEC-04 supersession and replacement FR-IAM-01 wording to the decision record.
- [x] Propose mobile public client ID, allowed grant types and scope, explicit configured web-client allowlist, 15-minute access and 14-day absolute refresh duration, current fan-only/role-less restrictions, and eligibility changes after issuance. Document `oidc_subject` mapping to the existing Identity GUID in `sub`. Production web client IDs/callbacks are deployment inputs that need confirmation before activation.
- [x] Write the independent [acceptance inventory](acceptance-cases.txt) and [test mapping](test-mapping.md) for existing suites. Cover valid and adversarial use, errors, concurrency, dependency failure, transport, claims, and cross-client access. Preserve existing tests during migration.
- [x] Review how to register the production mobile client idempotently using OpenIddict's application manager with explicit configuration and rollout enablement. The proposed provisioning design is documented; it does not repurpose the local `fanverse-local` test registration.
- [x] Record human review of the detailed feature specification and acceptance criteria before runtime changes. Actual production web client IDs and callbacks remain deployment inputs required before activation.

**Exit** Reviewed specification, decision record, proposed client contract and mapped acceptance cases. No runtime changes are required for this phase.

## Phase 1 — Shared issuer foundation and authorization boundaries

- [ ] Introduce shared issuer configuration and a principal factory in the Authentication feature, with the existing Identity GUID, explicit allowed scopes/resource, trusted client/session information and private security stamp. Keep stamp and internal metadata out of returned public claims.
- [ ] Register the public native mobile client with only token, revocation, custom-grant and refresh permissions. Preserve web grants and redirect URI/PKCE rules. Gate custom issuance with a separate explicit configuration switch that defaults off.
- [ ] Enforce the organization staff-web policy using trusted registered web-client or authorization metadata before enabling mobile issuance. Test protected routes with tokens from both clients, including a mobile subject that has organization staff membership and role changes after issuance.
- [ ] Adapt profile validation for new OpenIddict mobile access tokens while temporarily retaining legacy mobile credentials where enabled. Validate issuer, audience, expiration and authorization status. Preserve ownership checks from `sub`.
- [ ] Run browser login, PKCE, logout, refresh, profile and organization regression tests on isolated PostgreSQL.

**Exit** Separate client permissions, one identity mapping, correct web/mobile authorization boundaries, feature off by default, and unchanged browser behavior.

## Phase 2 — Initial native sign-in grant

- [ ] Implement `MobileLoginGrantHandler` (suggested name) using OpenIddict's token-request handling pipeline. Keep protocol and HTTP handling in the API feature; separate credential verification from token issuance with the existing Identity-backed service. Reuse `AccountAuthInput` and appropriate existing password work, without adding a second password storage mechanism.
- [ ] Bound request/header/form sizes, validate content type and parameters and prevent repeated or ambiguous values. Verify registered client and custom-grant permission before expensive password checks. Enforce confirmed email, account lockout, existing fan-only role restrictions, and reject unsupported MFA rather than issuing a session without its required second factor.
- [ ] Apply account, IP and shared budgets before hashing, with generic credential failures and equivalent bounded dummy work for unknown/ineligible accounts. Preserve failed-attempt updates and successful reset of lockout counters. Set explicit shared Identity lockout policy and document thresholds. Keep locks scoped to a single account and transactions short; define concurrency control for failures and password reset.
- [ ] Create a fresh OpenIddict authorization for each successful initial login. Carry the security stamp through the existing account-lock/stamp-check transaction so a concurrent password reset cannot leave a valid stale grant. Use OpenIddict's issuance pipeline for the token response.
- [ ] Verify successful login with email/password, same account identity and API access as web, independent device grants, disable switch, invalid/missing credentials, unknown and disallowed clients, prohibited grants/scopes, malformed/oversize requests, confirmed/locked/staff/MFA eligibility, credential timing behavior, failed write and reset races. Assert rejection responses do not reveal account existence and no tokens are issued on failure.

**Exit** The new endpoint issues the correct OpenIddict access/refresh pair through an isolated test client. The web flow still passes. Mobile issuance remains disabled outside authorized test environments until the final release gates.

## Phase 3 — Refresh, revocation and account lifecycle

- [ ] Exercise the existing `ValidateGrantAccount`, `RefreshTokenRedemption` and `SessionRevocation` handlers with real mobile OpenIddict tokens. Verify mobile eligibility at refresh and ensure scopes and client binding cannot escalate or change.
- [ ] Verify refresh lifetime remains bounded by the first grant. One valid predecessor can be redeemed once. Concurrent reuse or a redeemed predecessor revokes the affected authorization family, including a concurrently issued successor. Independent devices, web grants and other users remain usable. Wrong-client attempts must not revoke the victim's grant.
- [ ] Ensure `/connect/revoke` supports current-device logout using the mobile refresh token, including a refresh/logout race and an eligible redeemed predecessor. Verify repeated logout and unknown-token handling, and that access validation rejects the revoked authorization.
- [ ] Update logout-all and password-reset revocation to cover all active OpenIddict authorizations for the account plus legacy sessions during migration, with current-password confirmation and atomic outcomes as applicable. Cover account policy/security-stamp change, failure rollback and concurrent initial sign-in/refresh. Preserve browser logout behavior and cookie status handling.
- [ ] Extend existing refresh, logout and recovery tests with native grants and different clients. Include expiration, tampering, wrong token type, cross-client presentation, replay, database outage and interrupted issuance. On a failed token response after redemption, define fail-closed recovery instead of blindly retrying a consumed credential.

**Exit** Rotation, reuse detection, current-device logout, logout-all and reset are demonstrated on PostgreSQL with real new tokens and web regressions.

## Phase 4 — Security and performance verification before handoff

- [ ] Apply HTTPS-only checks to token and revocation endpoints and verify HTTP credential submissions cannot reach password processing. Verify trusted proxy configuration, production issuer/certificates, token audience and cookie behavior; no disabled TLS validation in Flutter.
- [ ] Add safe structured events for failed login, lockout, throttling, unusual client requests and refresh reuse. Keep passwords, raw token values, credential proofs, request bodies and unnecessary PII out of application, OpenIddict, proxy and Flutter logs.
- [ ] Account for the existing limiter's process-local budgets. Establish shared effective limits across replicas before production rollout, with IP/account/global budgets and abuse monitoring. Test shared-network fairness and distributed attempts, limiting request work before hashing and bounding resource usage.
- [ ] Exercise concurrent login for separate accounts, contested logins, refresh/revoke races, database lock waits, connection-pool pressure, hashing cost and multiple replicas. Establish a measured performance baseline and target workload with the team (10,000 registered users is distinct from 10,000 simultaneous requests). Record throughput, error rate, latency, database contention and resource use against that workload.
- [ ] Build and run affected security, integration and regression suites. Execute the full solution quality gates and review threat cases, configuration, logs and migration implications. Record actual results and unresolved release risks.

**Exit** Reviewed security report with findings resolved or accepted by the responsible owner, real integration evidence, contract verified from the API response and defined deployment constraints.

## Phase 5 — Flutter handoff and integration

- [ ] Update `docs/api/auth-v1.openapi.yaml`, `docs/api/sprint-01.md`, client handoff and setup/configuration docs for the verified path. Send the verified token endpoint, client ID, grant type, scopes, JSON field names, token lifetime, errors and examples to the Flutter team after authorization to send.
- [ ] Define Flutter acceptance for native login/signup/reset, verified deep links, secure token storage, atomic replacement of rotated credentials, refresh serialization, no secret embedded in app, retry handling, offline/restart behavior, logout and forced sign-in after reuse/revocation. Keep access tokens out of ordinary logs and storage where feasible. Clear password input after use.
- [ ] Exercise both platforms with the updated client when available. Verify that guest and staff routes remain correctly restricted and that duplicate login, login failure, app kill after refresh and lost response fail safely.
- [ ] Coordinate web base URL, CORS where browser token exchange requires it, web callback and end-session configuration as a separate integration check.

**Exit** Working client contract and documented Flutter acceptance results. Any unavailable device/staging evidence is recorded as pending and gates production rollout.

## Phase 6 — Controlled cutover and retirement

- [ ] Enable the new mobile path on the approved deployment after prerequisite gates. Keep a short, controlled coexistence period if any legacy mobile sessions are active. Prevent new legacy issuance at cutover, and keep refresh/revocation/reset behavior consistent while old sessions are accepted. Coordinate the final expiry or revocation and re-login requirement with the team.
- [ ] Disable legacy mobile refresh and validation together after old clients/sessions have been handled, while preserving native registration, account recovery and logout-all functionality. Remove legacy-only services and routing, update profile validation and account reset dependencies, and update documentation/tests to the single-issuer contract.
- [ ] Assess whether legacy tables can be retained until their retention and rollback window ends. Any later data-removal migration requires separate review and authorization; do not drop existing tables at cutover. Provide a rollback path using configuration and compatible schema until retirement is confirmed.
- [ ] Execute final full regression tests and verify one issuer for newly minted tokens, no legacy issuance endpoints active, no accidental authorization expansion, and no stale accepted sessions. Record security review, CI, staging and device acceptance in `verification.md`.

**Exit** OpenIddict alone issues new web/mobile session tokens. Existing account identities and contracts for account management continue to operate. Legacy session issuer is retired under an approved cutover and rollback plan.

## Test strategy and verification gates

Reuse the independent cases in phase 0 and preserve tests under `tests/FanVerse.IntegrationTests/Features/Authentication/Browser`, `Mobile`, `PasswordRecovery`, `Registration`, `Features/Profiles` and `Features/Organizations`. Extend the existing HTTPS and isolated PostgreSQL fixtures. Unit tests cover deterministic validation and policy logic when there is a useful isolated seam. Integration tests cover real OpenIddict protocol dispatch, Identity state, persistence transactions, key validation, request limits and authorization. Cross-replica, load and Flutter acceptance checks require the corresponding environments. Every phase records command, result, acceptance case ID and pending issue before proceeding.

Quality commands: `dotnet restore FanVerse.slnx`, `dotnet build FanVerse.slnx --configuration Release --no-restore`, `dotnet test FanVerse.slnx --configuration Release --no-build`, `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore`, `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore`, and `git diff --check`. Use `scripts/verify.ps1` for available local gates. No build/test execution is claimed by this plan.

## Sources for design review

- OpenIddict application permissions: https://documentation.openiddict.com/configuration/application-permissions.html
- RFC 6749 sections 2.2 and 4.5 (client identifiers and extension grants): https://www.rfc-editor.org/rfc/rfc6749.html
- RFC 9700 sections 2.2, 2.4 and 4.14 (credential exposure and refresh protection): https://www.rfc-editor.org/rfc/rfc9700.html
