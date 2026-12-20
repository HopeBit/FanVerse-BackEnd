# Unified OpenIddict issuance for Flutter

**Status** Architecture direction accepted as relayed by the backend developer on 2026-12-20. The backend developer reviewed the phased plan and explicitly authorized implementation after receiving this detailed specification and checklist, including appropriately scoped commits. See the [approval record](#acceptance-and-approval-record), [plan](plan.md), and [acceptance cases](acceptance-cases.txt).

## Scope and requirements

Use a single FanVerse-hosted OpenIddict issuer for web and Flutter. Browser sign-in retains Authorization Code with PKCE. Flutter submits its native sign-in form over HTTPS using a first-party extension grant. Both flows authenticate existing ASP.NET Core Identity accounts. The stable account identifier in the token `sub` and the profile API remains the `ApplicationUser.Id` GUID. It is the account subject in the current single-issuer model; any future external identity mapping must qualify its subject with the issuer.

Keep native email-first registration, account verification, password recovery, `GET/PATCH /v1/me`, and organization membership checks. Retire the opaque mobile token issuer after a verified transition. No user, role, membership, or password migration is required for this design. Social sign-in, external provider adoption, new user roles, MFA enrollment, passkey rollout, and removal of legacy database tables are outside this work unit.

| Requirement | Acceptance focus |
| --- | --- |
| FR-IAM-01 / DEC-04 | Shared issuer, native sign-in exception, existing OIDC web flow, account lifecycle |
| FR-IAM-03 | Client/grant restrictions, server-side role and tenant isolation |
| FR-IAM-04 | Same account identity and own-profile access on both platforms |
| NFR-03 / SEC-10 | HTTPS, bounded credential processing, token protection and privacy-safe logging |
| SEC-09 | Rotation, reuse detection, committed revocation and account-wide invalidation |
| NFR-16 | Tested configuration, controlled transition, rollback and release evidence |

## DEC-04 and FR-IAM-01 amendment

The architecture direction replaces the separate native token issuer selected in [ADR-006](../../docs/architecture/DECISIONS.md#adr-006--first-party-flutter-sessions). Record this change in [ADR-007](../../docs/architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter). Preserve the earlier signed-off amendment and supplied SRS as historical source documents. Submit the following replacement text for the authentication portion of FR-IAM-01 in the next SRS revision:

> FanVerse shall provide secure registration and sign-in using a single FanVerse-hosted OpenIddict token issuer and shared account identity. Web sign-in shall use OIDC Authorization Code with PKCE. As an explicit DEC-04 exception, the official first-party Flutter app may authenticate directly through a restricted custom grant over HTTPS using native screens. That initial exchange is an application-specific OAuth extension and is outside the standard OIDC authentication flow. Both channels shall enforce short-lived access credentials, appropriate session-renewal protections, account eligibility, and server-side authorization and revocation. The legacy separate mobile issuer shall be retired after verified migration.

Verification: demonstrate both sign-in paths with the same account subject and issuer, denied cross-client and cross-tenant access, refresh rotation and replay response, device logout, password recovery, security controls, and the controlled retirement of the legacy issuer. DEC-04's unrelated tenant policy, operational and release decisions remain subject to their existing requirements.

The extension grant submits user credentials through the mobile app. RFC 9700 section 2.4 prohibits the standardized Resource Owner Password Credentials grant and explains risks that also apply to this direct credential exchange. This design requires the explicit private first-party exception, with no claim of standard native OIDC or full OAuth security BCP compliance. A public `client_id` identifies a registration and does not authenticate an installed app. Credential interception in a compromised or counterfeit app remains a residual risk. Reject accounts requiring additional authentication factors until a supported MFA/passkey flow exists. Review that risk before release.

## Client and request contract

The following values are the proposed compatibility contract for implementation and integration tests. Publish them to the client team after successful verification against actual HTTP responses.

| Item | Contract |
| --- | --- |
| Mobile client ID | `fanverse-mobile`, public native client without a client secret |
| Custom grant | `urn:fanverse:grant-type:mobile-login` |
| Issuer | Existing configured canonical HTTPS `Auth:Issuer` |
| Endpoint | `POST /connect/token` with `application/x-www-form-urlencoded` |
| Resource/audience | `fanverse-api` |
| Scope | Flutter requests `offline_access` for a renewable session. An omitted scope may issue an access-only session. Deny `openid`, unrelated API scopes and all unsupported scopes for this initial grant. |
| Access lifetime | 15 minutes, subject to earlier revocation and existing validation clock-skew policy |
| Refresh lifetime | Absolute 14 days from initial grant, with rotation and zero reuse grace |
| Identity and permissions | Stable `sub`, issuer and API audience. Use authenticated, server-owned authorization origin and client metadata for channel checks. Never accept roles, account ID, issuer, resource or authority from the login form. |

Example initial request (synthetic data):

```text
POST /connect/token
Content-Type: application/x-www-form-urlencoded

grant_type=urn%3Afanverse%3Agrant-type%3Amobile-login&client_id=fanverse-mobile&email=user%40example.com&password=EXAMPLE_ONLY&scope=offline_access
```

Expect successful renewable sign-in to return HTTP 200 with OpenIddict's OAuth JSON contract: `access_token`, `token_type` (`Bearer`), `expires_in`, `refresh_token` and `scope` when applicable. An initial mobile grant does not return an `id_token`, authorization code, redirect or Identity cookie. Set `Cache-Control: no-store` and `Pragma: no-cache` on token responses. Treat access/refresh strings as opaque to Flutter even if the issuer uses JWT internally.

For a refresh submit `grant_type=refresh_token`, `client_id=fanverse-mobile`, and `refresh_token` to the same endpoint. Omitting scope retains the permitted original scope. Scope escalation and presenting another client's token fail. The replacement token pair must be installed atomically in platform-protected storage. Serialize refresh requests and avoid automatic retry of an uncertain or consumed refresh credential.

For a current-device logout submit `client_id=fanverse-mobile`, `token=<refresh-token>`, and `token_type_hint=refresh_token` to `POST /connect/revoke`. A committed revoke closes the corresponding authorization; repeat calls are safe and unknown tokens do not reveal information. The existing `POST /v1/auth/sessions/revoke-all` retains a valid mobile bearer plus current-password confirmation and revokes all sessions for its authenticated account. Existing registration and recovery endpoints retain their JSON contract.

### Errors and request limits

| Condition | Proposed observable result |
| --- | --- |
| Missing, malformed, duplicated or conflicting required form parameters | OAuth `invalid_request` (400); no new grant |
| Unregistered client, disallowed grant, unsupported grant type or scope | Protocol-standard client/grant/scope error from OpenIddict; no password processing for unauthorized clients |
| Bad password, unknown account, unconfirmed email, locked account, restricted role, unsupported MFA or no local password | `invalid_grant` (400) with the same public error description; no account-existence detail |
| Invalid, expired, consumed or incompatible refresh token | Protocol `invalid_grant`; authenticated replay revokes only its family |
| Excess admitted attempts | 429 and `Retry-After`, including before password work |
| Request exceeds configured bound | Reject before password work, use 413 for body size violations |
| Database, issuer or issuance dependency fails | Fail closed; return safe transient/server error, distinguish from credential failure without exposing internals. Never confirm uncommitted revocation. |

Reuse `AccountAuthInput` (trim and validate an email up to 256 characters), Identity's email normalizer, and exact password processing (1–1024 characters, preserving spaces and Unicode; do not reinterpret historical passwords according to signup policy). Bound encoded form request size and parameter count before parsing or hashing. Start from the existing 8 KiB body bound, validate compatibility for percent-encoded supported values, and adjust the bound explicitly if needed to admit every valid email/password combination. Reject ambiguous fields. Client or role fields supplied outside the accepted form cannot influence the principal.

### Account eligibility and rate controls

Reuse Identity's account and password store. A mobile initial exchange and refresh require a confirmed email, local password, an unlocked account, no unsupported second factor, and no role other than `Fan`. Preserve current role-less-account eligibility. Mobile access remains restricted to eligible fan/role-less accounts: removal of email confirmation, enabling MFA or acquiring another role must remove mobile access at the next protected request. Temporary failed-login lockout blocks new login and refresh without automatically terminating unrelated otherwise-valid access grants, consistent with the existing session behavior. Account deletion, password reset and account-wide revocation invalidate the affected authorizations. Verify these transitions through the real token validation path.

Use Identity failed-attempt counts shared by browser and Flutter. Establish explicit initial lockout settings of 5 consecutive failures and a 5-minute lockout as proposed defaults. Successful eligible authentication resets the consecutive-failure count. Serialize account state updates so concurrent failures cannot skip the threshold. Preserve browser sign-in behavior.

Use three independently enforced budgets before expensive password work: normalized account (10/minute), source IP (120/minute), and global (600/minute) as initial compatibility values from the existing mobile service. These are configurable starting values, subject to load and shared-network fairness checks. Different accounts behind one IP do not share the account budget. Enforce bounded, shared effective limits across replicas before production release. The chosen shared implementation must use a reviewed deployment dependency; do not silently add an infrastructure service. Avoid raw emails in keys or logs, unbounded attacker-controlled partitions, and trusting client-supplied forwarded IPs.

### Session boundaries and race handling

- Each successful initial login creates its own ad hoc authorization with server-owned origin/client metadata and the current account security stamp. The credential check and authorization attachment must be consistent with the account-lock and stamp-check mechanism. No stale authorization may survive a completed password reset.
- Reuse the existing OpenIddict token, rotation and authorization revocation pipeline. Redemption is atomic. An authenticated replay of a consumed refresh revokes only that authorization family, including successors issued during a race. An incorrect presenter must not revoke a different client's family.
- Validate token issuer, audience, intended use, expiration and committed authorization state on every protected request. Keep internal security stamps and private authorization metadata out of returned user claims. Expose only the trusted client metadata needed by authorization checks.
- Organization staff operations require a server-identified web grant from the explicit registered web-client allowlist and existing current database-backed membership and operation permission checks. A mobile token, including one minted before role promotion, cannot become a web staff credential. Deny if origin/allowlist evidence is absent. No mobile token may use web grant permissions.
- Account-wide logout and committed password reset revoke both channels and any enabled legacy sessions with consistent account state. Prevent stale initial login and in-flight refresh from escaping that revocation. Keep other accounts and independent device sessions active when only one family is revoked.
- A storage or transaction failure leaves no usable partial new authorization. A failed response after commit may leave a valid authorization, so a client cannot assume a failed refresh response permits retry. Record safe recovery and cleanup behavior. The protocol must never claim committed logout when the write failed.

## Client provisioning and rollout design

Register the new client explicitly through `IOpenIddictApplicationManager` using a controlled provisioning operation, following the existing explicit local registration pattern in `Program.cs` but with separate production-safe configuration and no automatic migration or test-user registration. The mobile descriptor has `ApplicationType=Native`, `ClientType=Public`, token and revocation endpoint permissions, extension permission `OpenIddictConstants.Permissions.Prefixes.GrantType + grantType`, and refresh-token grant permission. Preserve OpenIddict application permissions and enforce the mobile scope restriction in the grant handler; the framework treats the standard `offline_access` scope specially. Do not grant authorization, end-session, implicit, password, client-credentials or authorization-code permissions to this mobile registration.

Create if absent and compare the existing descriptor to the intended allowed configuration before updating. The operation is idempotent and fails closed on a conflicting client identity or unsafe permissions. Changes to registered production application descriptors are explicit deployment operations. Use isolated test applications for integration tests. The current checkout contains the Development-only `fanverse-local` registration but no verified production web client ID; the deployment owner must supply trusted web client IDs and callback URIs before activation. The web allowlist may use a fixture-owned client during tests. Never classify a client solely by public values from the incoming form.

Use separate explicit configuration for new mobile issuance, legacy issuance, legacy validation/revocation, and account links. New issuance defaults off. During verified coexistence both token types resolve to the same user for profile access and account-wide revocation. At approved cutover, stop legacy login, preserve old-session refresh/revocation while they expire or are revoked, then retire legacy validation and refresh together. Keep the additive schema and existing key material during the rollback window. Rolling back issuance does not restore revoked credentials or delete users. Production release requires operational, security, and device acceptance from the plan.

## Acceptance and approval record

The [acceptance inventory](acceptance-cases.txt) defines the planned observable behavior with stable IDs; the [test mapping](test-mapping.md) records only inspected existing test scenarios and proposed extensions. [Verification](verification.md) records only completed checks and outstanding evidence.

| Decision or review | Responsible reviewer | Evidence and scope |
| --- | --- | --- |
| Select web Authorization Code + PKCE, Flutter restricted custom grant on the same OpenIddict issuer, common identity/claims, legacy issuer retirement | Tech Lead (role identified in the provided message) | Backend developer relayed the Tech Lead's decision in the implementation conversation on 2026-12-20. The message requires client restriction, short access lifetime, refresh rotation/reuse detection, rate limits, lockout, anomaly logging, HTTPS and security review, with a formal DEC-04 exception. [Repository decision record](../../docs/architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter). External permalink and personal reviewer name were not supplied. |
| Begin the phased work | Backend developer | The same conversation: requested the plan first, then authorized proceeding after reviewing its seven phases, proposed endpoint, safeguards and acceptance checklist. [Plan](plan.md). |
| Detailed specification and acceptance-case review | Backend developer | Implementation conversation, 2026-12-20. After receiving the written specification, checklist and explicit request for its approval, the developer instructed implementation with appropriate commits and alignment with current GitHub rules. |
| Production activation and device acceptance | Deployment/security and mobile delivery owners | Pending actual verification and release authorization. |

### Primary references

- [OAuth 2.0 extension grants and public client identifiers (RFC 6749)](https://www.rfc-editor.org/rfc/rfc6749.html#section-4.5)
- [OAuth security BCP, direct password exchange and refresh protection (RFC 9700)](https://www.rfc-editor.org/rfc/rfc9700.html#section-2.4)
- [OpenIddict application permissions](https://documentation.openiddict.com/configuration/application-permissions.html)
