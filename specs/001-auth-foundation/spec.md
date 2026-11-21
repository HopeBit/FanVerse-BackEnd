# FanVerse email and password sign-in

**Status** DRAFT. The developer selected OpenIddict in [ADR-004](../../docs/architecture/DECISIONS.md#adr-004--fanverse-hosted-token-issuance-with-openiddict).

**Goal** Allow a registered user to sign in with an email address and password and use a JWT access token to make authenticated requests to FanVerse API. This is a product feature intended for production.

**Source** `FV-SRS-001`, section 5.1, `FR-IAM-01` for registration and sign-in and `NFR-04` for access enforcement on the server. See the [traceability index](../../docs/requirements/TRACEABILITY.md).

## Scope

- Verify local credentials against the existing ASP.NET Core Identity account store. Use FanVerse-hosted OpenIddict and Authorization Code with PKCE to issue a JWT access token for FanVerse API after a successful sign-in.
- Validate the access token at the API boundary before protected operations run. Product authorization continues to apply after authentication.
- This slice assumes an existing account. Implement public sign-up after the profile foundation. Keep Google and Microsoft sign-in and changes to organization membership or roles in their own scope. Defer Flutter integration until the backend flow is ready.

## Acceptance criteria

| ID | Scenario | Expected behavior | Requirement |
|---|---|---|---|
| AC-01 | A registered user submits the correct email address and password. | The client receives a signed JWT access token for FanVerse API with an expiration and a subject that resolves to the user's Identity account. The API accepts it as proof of identity on a protected request and then evaluates the route's permissions. | `FR-IAM-01`, `NFR-04` |
| AC-02 | A caller submits an unregistered email address or a registered email address with the wrong password. | Both attempts return the same public failure status and message. Neither attempt issues an access token. | `FR-IAM-01` |
| AC-03 | A caller requests a protected route with a missing, malformed, expired, or untrusted token. | The API returns `401` before the protected operation runs. Cases include an invalid signature, issuer, or audience. | `FR-IAM-01`, `NFR-04` |

### Refresh and code exchange acceptance criteria

| ID | Scenario | Expected behavior |
|---|---|---|
| AC-04 | A first-party native client registered with implicit authorization and refresh permission requests `offline_access` during Authorization Code with PKCE. | The normal FanVerse sign-in continues directly to the client callback. Exchanging the code returns an access token and a refresh token. An otherwise successful sign-in without `offline_access` returns an access token without a refresh token. A client without refresh permission cannot obtain offline access. |
| AC-05 | The same client submits its current refresh token to `POST /connect/token`. | Return a new access token and a replacement refresh token. Preserve the same subject, audience, granted scope limits, and original refresh deadline. The new access token authenticates to `/v1/me`. |
| AC-06 | The client presents an expired, revoked, malformed, or already used refresh token, or presents a refresh token issued to another registered client. | Deny renewal without issuing tokens. Once the correct presenter is verified, confirmed reuse invalidates the associated authorization. Concurrent redemption returns at most one successful token response. A confirmed optimistic concurrency conflict during redemption is treated as reuse. Independently issued grants remain usable. |
| AC-07 | An account is deleted, locked, no longer eligible to sign in, or its Identity security stamp changes after the initial sign-in. | Deny renewal with a generic `invalid_grant` protocol error. |
| AC-08 | Redemption encounters a persistence failure or the outcome of its write cannot be confirmed. | Deny renewal with a generic server error and issue no tokens. Preserve the authorization. If the failure occurred before the write, the original refresh token remains valid and can be retried after recovery. |
| AC-09 | A client exchanges an authorization code after the account was deleted, locked, became ineligible, or changed its security stamp. | Deny exchange with a generic `invalid_grant`, regardless of the scopes on the code. Keep the security stamp inside protected authorization codes and refresh tokens. Exclude it from access and ID tokens. |

## Security and data

- Use HTTPS for sign-in and authenticated API requests. Keep credentials, signing keys, and raw tokens out of logs and source control.
- Use rolling refresh tokens with no reuse leeway and a fixed 14-day deadline. Serialize refresh requests on the client. If a successful rotation response is lost, start a new authorization flow.
- Revocation applies to the affected ad-hoc authorization. An already-issued access token can remain usable for the rest of its 15-minute lifetime. Immediate revocation on sensitive API operations remains a separate policy decision.
- Reuse the existing Identity users and credential verification. Schema changes or account creation are separate scope decisions. Define limits on repeated sign-in attempts in the implementation plan.
- An email address used for sign-in identifies at most one Identity account. Compare emails using Identity's normalized value and reject account writes that would duplicate that value. The implementation plan covers the database constraint and the rollout for existing accounts.
- `ADR-004` records the framework and flow chosen to address the OIDC sign-in requirement. `DEC-04` still tracks production configuration and tenant policy. Verification of `FR-IAM-01` also needs an account provisioning path.

## Decisions for the implementation plan

- Specify the issuer, audience, token lifetime, signing-key handling, and how the client's authenticated session ends.
- Define the client-facing sign-in contract, error shape, and protected product endpoint used to verify the acceptance criteria. See the [implementation plan](plan.md).
