# Flutter authentication implementation plan

**Status** Accepted and in implementation. [SRS amendment](../../docs/requirements/FanVerse_SRS_FR-IAM-01_amendment.pdf) · [Approval record](spec.md#approval-record) · [Architecture review](architecture-review.md) · [Verification checklist](verification.md)

## Verified baseline

The existing browser flow uses the Identity application cookie and OpenIddict Authorization Code with PKCE. OpenIddict verifies the grant's state for API access, and `GET/PATCH /v1/me` uses the validated account GUID. Email-first signup creates the password after email verification. The local recovery code resets the password and revokes the user's web grants in one transaction. The architecture review ran 41 existing tests over HTTPS and isolated PostgreSQL 17 with zero failures or skips. That run covered the inspected backend worktree at `561928b`, including local recovery changes. [Baseline verification](architecture-review.md#evidence-from-this-review) · [Sign-in and profile handoff](login-profile-handoff.md)

## Ordered delivery

| Phase | Scope | Exit check |
| --- | --- | --- |
| **0. SRS and security review** | Record the accepted Flutter boundary, the existing web OIDC flow and the SRS amendment. | Keep the implementation scope and decision in the feature specification. |
| **1. Native sign-in and profile** | POST credentials directly from Flutter to FanVerse. Validate with Identity, create a mobile session and accept both access credential types on the existing profile API. | A confirmed account resolves to the same GUID and profile through both paths. Wrong credentials and token type, stale account state and cross-account access fail. Production issuance stays disabled. |
| **2. Refresh and current-device sign-out** | Rotate once within the 14-day deadline, revoke on eligible replay, serialize Flutter refresh, and make device revocation idempotent. | Concurrency and network loss cases behave as specified. The revoked device loses API access while independent sessions continue. |
| **3. Account-wide session invalidation** | Coordinate mobile sessions, web grants and the Identity Security Stamp for password reset. Logout-all verifies a current mobile bearer and the current password in the revocation transaction. Authenticated password change and permanent disable are separately scoped account operations. | Recovery and logout-all invalidate both channels after commit. A failed update rolls back, and a second account is unaffected. |
| **4. Native signup and recovery screens** | Reuse the existing proof-based mail flows. Use verified Android App Links and iOS Universal Links to finish in Flutter, with password-after-email-verification and link-based reset. | Verify request, link, completion, expiry, cross-device delivery, wrong-purpose proof and app-absent behavior, and retain web flows. |
| **5. Staging and rollout** | Exercise all flows on Android and iOS. Verify HTTPS, real SMTP, replica consistency, audited schema upgrade, key rollover, privacy and rollback. | Release sign-off identifies the backend and Flutter revisions, executed CI tests, device evidence and the approval to enable issuance. |

See the [architecture roadmap](architecture-review.md#14-phased-implementation-roadmap) for estimates, dependencies and rollback per phase.

## Phase 1 implementation slice

**Objective** An eligible account submits `POST /v1/auth/sessions` from a native-style HTTPS JSON client, then reads its own profile from `GET /v1/me`. The same credentials and profile continue to work through the browser flow. This phase is for isolated acceptance. Flutter should demonstrate the form and API call against the isolated instance when an app build is available. Device evidence gates release.

### Contract to review

| Operation | Expected behavior |
| --- | --- |
| `POST /v1/auth/sessions` | Accept bounded `email` and `password` JSON. Return `201` with `accessToken`, `refreshToken`, `tokenType`, `accessExpiresIn` and `refreshExpiresAt`. No browser session is created. Credentials expire within 15 minutes for access and 14 days absolute for refresh. The refresh credential has no callable renewal route until Phase 2. |
| Login rejection | Return `400` for malformed input, generic `401` for ineligible accounts or invalid credentials, `429` for throttled requests, and `503` for unavailable dependencies. Treat unsupported MFA as ineligible, apply rate limits before expensive verification, and exclude auth data from logs. |
| `GET/PATCH /v1/me` | Route one bounded bearer credential to its specific validator and derive ownership from the validated GUID. Preserve the existing response body, allowed PATCH fields and validation semantics. Missing/malformed/wrong-purpose or expired credentials fail as unauthorized. Infrastructure uncertainty must fail closed. |

### Work in dependency order

1. **Persistence.** Add the proposed session and token entity mappings to `src/FanVerse.Infrastructure/Persistence`. Store token digests only. Model the account FK, family state, fixed expiry, and per-generation uniqueness. Use real PostgreSQL in acceptance. Review the additive migration separately with its SQL, impact and rollback before generating or applying it.
2. **Issuance.** Add a use case and store contract under `src/FanVerse.Application/Authentication` and an EF implementation in Infrastructure. Reuse Identity verification and failure lockout without creating an application cookie. After verification, lock the account and recheck eligibility and Security Stamp before committing the session and credential pair. An account change or failed commit must leave no usable credential.
3. **HTTP admission.** Add the proposed `MobileSessionController.cs` and `MobileSessionAuthenticationHandler.cs` in API. Register issuance and validation gates default-disabled. Use an explicit profile authorization policy with deterministic bearer dispatch. Reuse OpenIddict validation for current bearer credentials and keep the browser scope unchanged. Update `docs/api/auth-v1.openapi.yaml` in the implementation PR.
4. **Verification.** Add scoped tests in `tests/FanVerse.IntegrationTests/Features/Authentication/Mobile/Sessions/MobileSessionTests.cs` and run the following cases in an isolated HTTPS/PostgreSQL fixture. Run the existing full auth suite so the web behavior remains covered, and verify the TRX has zero skipped tests.

### Proposed Phase 1 acceptance tests

| Test | Expected result |
| --- | --- |
| Shared internal identity | A confirmed existing account gets `201` without `Set-Cookie`. Its mobile access returns the same GUID and profile as a valid OpenIddict token for that account. No second account row is added. |
| Profile ownership | A second account cannot select the first user's profile using a supplied ID. PATCH changes only the authorized caller's submitted allowed fields. |
| Admission rejection | Unknown email, wrong password, unconfirmed email, locked account and unsupported MFA return equivalent `401` responses. A shared-NAT test shows identifier limits and the shared IP budget operating independently. |
| Credential separation | Wrong issuer/audience or invalid OpenIddict bearer, ID token, either refresh token, browser cookie, malformed or duplicate bearer, expired mobile access and forged prefix all fail API authentication. |
| Account and transaction race | A password/stamp change between credential validation and issuance blocks stale issuance. A persistence failure rolls back session and credential creation. An unavailable validation store produces no authenticated identity. |
| Defaults and compatibility | Issuance is disabled by default and the web login, PKCE, refresh, revocation and profile regression tests still pass. |

**Rollback** Keep production disabled. If the gated acceptance deployment needs to roll back, stop issuance, invalidate its test sessions, and retain additive schema until reviewed cleanup. The release gate holds until the complete mobile lifecycle, including cross-channel password reset and device revocation, has passed [verification](architecture-review.md#15-testing-strategy-and-acceptance-criteria).
