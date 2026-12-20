# Unified OpenIddict issuance for Flutter — implementation plan

**Status** Plan presented and implementation authorized by the backend developer on 2026-12-20. The Tech Lead selects Authorization Code + PKCE for web, a restricted first-party custom grant for Flutter, a shared issuer and controlled retirement of the previous mobile issuer. The detailed specification was accepted for implementation. Local backend implementation and verification are recorded below; device, deployment and release evidence remain separately tracked in [verification](verification.md).

## Goal and scope

Flutter keeps its native login, registration, recovery and logout experience. ASP.NET Core Identity verifies credentials and manages the existing accounts. OpenIddict issues access and refresh tokens for web and mobile using the same issuer, resource audience and stable user identity. Each device login has its own authorization and token family. Preserve web login, PKCE, cookie handling, web logout, profile contracts and existing organization restrictions. Keep native registration and recovery APIs because they implement account management use cases. Remove the previous mobile session issuer in a controlled cutover after the new path passes verification.

Requirements: FR-IAM-01 and DEC-04 (document the nonstandard mobile flow), FR-IAM-03 (role and tenant isolation), FR-IAM-04 (profile ownership), NFR-03 (secure transport and credentials), NFR-16 (release controls), SEC-09 (revocation), SEC-10 (sensitive information). The previous [Flutter specification](../006-flutter-auth/spec.md) and ADR-006 describe a separate opaque-token issuer, so record the superseding DEC-04 decision and FR-IAM-01 amendment while preserving the earlier decision history. See [traceability](../../docs/requirements/TRACEABILITY.md) and [architectural decisions](../../docs/architecture/DECISIONS.md).

## Inspected code and impact

| Existing component | Work needed |
| --- | --- |
| `OpenIddict/OpenIddictServiceCollectionExtensions.cs` (moved from Browser) | Add the custom flow and mobile handler to the existing issuer. Existing access lifetime is 15 minutes, refresh lifetime is 14 days, sliding expiry is disabled, and refresh reuse leeway is null. Keep authorization-entry validation and endpoint/grant permissions. |
| `Browser/OpenIddict/AuthorizationController.cs` | Extract shared principal creation from the current browser handler. It currently uses the Identity user GUID as `sub`, a private security stamp and resource `fanverse-api`. Maintain permitted web scopes and existing PKCE behavior. |
| `Browser/OpenIddict/AttachAccountAuthorization.cs` and `Infrastructure/Features/Authentication/AccountSessions/AccountSessionStore.cs` | The custom transaction-protected authorization creation currently applies only to code issuance at the authorization endpoint. Extend it to initial mobile sign-in; ensure password reset and sign-in cannot create surviving stale authorizations. |
| `OpenIddict/ValidateGrantAccount.cs` (moved from Browser) | Extend code and refresh exchanges with mobile eligibility on renewal while preserving stamp checks, authorization existence and web semantics. Initial mobile credential verification belongs in the new initial-grant handler. |
| `OpenIddict/Sessions/RefreshTokenRedemption.cs`, `SessionRevocation.cs`, and Infrastructure `OpenIddict/Sessions/RefreshTokenStore.cs` (moved from Browser) | Reuse the existing rotation, client presenter checks, atomic redemption and authorization revocation paths. Verify custom-grant authorizations use the same protections and have independent session families. |
| `Mobile/Sessions/MobileSessionController.cs`, `MobileSessionStore.cs`, `MobileLoginRateLimiter.cs`, `MobilePasswordWork` | Extract or reuse input validation, account eligibility, password verification, enumeration resistance, lockout and throttling. The legacy store currently issues opaque credentials. Separate verification from issuance and retain lockout updates. |
| `Mobile/MobileAuthServiceCollectionExtensions.cs` and `MobileSessionAuthentication.cs` | Profile authentication currently selects between opaque mobile credentials and OpenIddict tokens. Keep dual validation during coexistence and simplify after cutover. |
| `Mobile/Sessions/MobileAccountSessionController.cs` | Existing logout-all requires a mobile bearer and current password. Extend to validated mobile OpenIddict sessions and preserve account-wide revocation semantics. |
| `Organizations/Authorization/OrganizationAuthorizationExtensions.cs` | The existing staff-web policy only requires the OpenIddict validation scheme. Add an explicit trusted web-client/authorization requirement before mobile tokens are issued. Continue database-backed membership/role checks. |
| `Mobile/Accounts/MobileAccountController.cs`, `MobileAccountLinkController.cs` and account recovery/registration services | Preserve existing native signup, email verification, password reset and app-link contracts. Separate account operation configuration from legacy issuer switches. Re-test successful signup/reset followed by mobile-grant sign-in. |

Paths in the first column are relative to `src/FanVerse.Api/Features/Authentication` unless a different project or feature is indicated. Actual files and namespaces will follow the repository's feature conventions.

## Flutter contract (backend verified; deployment configuration pending)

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

- [x] Introduce shared issuer configuration and principal creation in `Authentication/OpenIddict`, preserving the Identity GUID, scopes/resource, trusted client metadata and private security stamp. Shared rotation and revocation handlers now live beside the issuer.
- [x] Implement explicit public native mobile client provisioning with only token, revocation, custom-grant and refresh permissions, idempotent validation of registration and a default-off issuance switch.
- [x] Enforce the staff-web policy using server-owned channel and allowlisted web client metadata, with membership and role checks. Exercise staff policy with browser and mobile credentials.
- [x] Adapt profile validation for new OpenIddict mobile access tokens while retaining legacy validation where enabled. Enforce current mobile account eligibility and existing issuer/audience/authorization checks.
- [x] Run browser login, PKCE, logout, refresh, profile and organization regression tests on isolated PostgreSQL.

**Exit** Separate client permissions, one identity mapping, correct web/mobile authorization boundaries, feature off by default, and unchanged browser behavior.

## Phase 2 — Initial native sign-in grant

- [x] Implement `MobileLoginGrant` in OpenIddict's pipeline and shared Identity-backed `MobileAccountCredentials` without adding a second password store.
- [x] Bound encoded requests and forms; validate single-valued parameters and client/grant restrictions before password checks. Enforce confirmed email, account lockout, fan-only eligibility and unsupported MFA rejection.
- [x] Apply process-local IP/account/global budgets before hashing; generic credential failures, bounded dummy password work, shared Identity failed-attempt counts and an explicit five-failure/five-minute lockout policy. Use account-local transaction locks for mobile credential verification.
- [x] Create a fresh authorization per successful login with security-stamp validation under the account lock. Verify reset between credential verification and authorization persistence rejects stale login.
- [x] Exercise real mobile sign-in, independent grants, disable switch, disallowed client, invalid scope, credential errors/eligibility, form/request limits, lockout and account-reset race.
- [ ] Complete the remaining exhaustive negative/fault-injection and timing-distribution cases from the independent inventory; confirm effective shared budgets across replicas under Phase 4.

**Exit** The new endpoint issues the correct OpenIddict access/refresh pair through an isolated test client. The web flow still passes. Mobile issuance remains disabled outside authorized test environments until the final release gates.

## Phase 3 — Refresh, revocation and account lifecycle

- [x] Exercise shared `ValidateGrantAccount`, `RefreshTokenRedemption` and `SessionRevocation` with mobile OpenIddict tokens. Verify presenter binding, account eligibility and replay family isolation.
- [x] Preserve the non-sliding 14-day refresh lifetime and atomic rotation. Test concurrent redemption/replay and independent grants with real tokens; existing browser tests cover the shared fixed-deadline behavior.
- [x] Support `/connect/revoke` for current-device logout. Verify real mobile grant revocation, wrong-client isolation and refresh/logout races, alongside the shared revocation regression suite.
- [x] Update logout-all to accept a validated mobile OpenIddict access token, confirm current password and revoke all channels atomically. Verify password reset revokes new grants and rejects an in-flight stale login; preserve legacy and browser regressions.
- [ ] Complete remaining new-path fault-injection, expiry and protocol edge cases in the independent inventory. The API guide defines fresh sign-in for an uncertain consumed refresh response.

**Exit** Rotation, reuse detection, current-device logout, logout-all and reset are demonstrated on PostgreSQL with real new tokens and web regressions.

## Phase 4 — Security and performance verification before handoff

- [x] Apply strict HTTPS-only checks to token and revocation endpoints; verify HTTP rejects before password processing in the isolated fixture. Production TLS and trusted forwarding remain release checks.
- [x] Add safe structured events for failed login, lockout, throttling, disallowed client and refresh reuse; keep credential values out of those events. Verify actual ingress and Flutter logging before release.
- [ ] Account for the existing limiter's process-local budgets. Establish shared effective limits across replicas before production rollout, with IP/account/global budgets and abuse monitoring. Test shared-network fairness and distributed attempts, limiting request work before hashing and bounding resource usage.
- [x] Exercise twelve simultaneous logins for separate accounts and real refresh/revoke/reset races in isolated PostgreSQL. Fix per-fixture connection pooling so the regression suite does not exhaust the test database's connections.
- [ ] Establish a measured multi-replica production workload baseline and targets with the team (10,000 registered users is distinct from 10,000 simultaneous requests). Record throughput, latency, resource and contention evidence.
- [x] Build and run the local integration/regression suite, whitespace check, OpenAPI validation and NuGet audit. Remediate the three identified advisories by updating the affected packages; record actual risk and release checks in verification.

**Exit** Reviewed security report with findings resolved or accepted by the responsible owner, real integration evidence, contract verified from the API response and defined deployment constraints.

## Phase 5 — Flutter handoff and integration

- [x] Update and validate `docs/api/auth-v1.openapi.yaml`, `docs/api/sprint-01.md` and setup/configuration docs. The team can use the checked-in contract for integration; actual deployment base URL remains to be supplied.
- [x] Define Flutter acceptance for native login/signup/reset, verified deep links, secure storage, atomic rotated-token replacement, serialized refresh, timeout recovery, local and server logout, and forced sign-in after reuse or revocation.
- [ ] Exercise both platforms with the updated client when available. Verify that guest and staff routes remain correctly restricted and that duplicate login, login failure, app kill after refresh and lost response fail safely.
- [ ] Coordinate web base URL, CORS where browser token exchange requires it, web callback and end-session configuration as a separate integration check.

**Exit** Working client contract and documented Flutter acceptance results. Any unavailable device/staging evidence is recorded as pending and gates production rollout.

## Phase 6 — Controlled cutover and retirement

- [ ] Enable the new mobile path on the approved deployment after prerequisite gates. Keep a short, controlled coexistence period if any legacy mobile sessions are active. Prevent new legacy issuance at cutover, and keep refresh/revocation/reset behavior consistent while old sessions are accepted. Coordinate the final expiry or revocation and re-login requirement with the team.
- [ ] Disable legacy mobile refresh and validation together after old clients/sessions have been handled, while preserving native registration, account recovery and logout-all functionality. Remove legacy-only services and routing, update profile validation and account reset dependencies, and update documentation/tests to the single-issuer contract.
- [x] Document retention of the additive legacy schema and controlled rollback using independent issuance/validation switches. Any later data removal requires separate review and authorization.
- [ ] Execute final full regression tests and verify one issuer for newly minted tokens, no legacy issuance endpoints active, no accidental authorization expansion, and no stale accepted sessions. Record security review, CI, staging and device acceptance in `verification.md`.

**Exit** OpenIddict alone issues new web/mobile session tokens. Existing account identities and contracts for account management continue to operate. Legacy session issuer is retired under an approved cutover and rollback plan.

## Test strategy and verification gates

Reuse the independent cases in phase 0 and preserve tests under `tests/FanVerse.IntegrationTests/Features/Authentication/Browser`, `Mobile`, `PasswordRecovery`, `Registration`, `Features/Profiles` and `Features/Organizations`. Extend the existing HTTPS and isolated PostgreSQL fixtures. Unit tests cover deterministic validation and policy logic when there is a useful isolated seam. Integration tests cover real OpenIddict protocol dispatch, Identity state, persistence transactions, key validation, request limits and authorization. Cross-replica, load and Flutter acceptance checks require the corresponding environments. Every phase records command, result, acceptance case ID and pending issue before proceeding.

Quality commands: `dotnet restore FanVerse.slnx`, `dotnet build FanVerse.slnx --configuration Release --no-restore`, `dotnet test FanVerse.slnx --configuration Release --no-build`, `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore`, `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore`, and `git diff --check`. Use `scripts/verify.ps1` for available local gates. No build/test execution is claimed by this plan.

## Sources for design review

- OpenIddict application permissions: https://documentation.openiddict.com/configuration/application-permissions.html
- RFC 6749 sections 2.2 and 4.5 (client identifiers and extension grants): https://www.rfc-editor.org/rfc/rfc6749.html
- RFC 9700 sections 2.2, 2.4 and 4.14 (credential exposure and refresh protection): https://www.rfc-editor.org/rfc/rfc9700.html
