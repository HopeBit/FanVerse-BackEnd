# FanVerse authentication and profile API v1

Product routes use a URL version segment. OAuth and OpenID Connect protocol routes use their discovery paths under the configured HTTPS issuer. The OpenIddict issuer metadata is available at `/.well-known/openid-configuration`. Use the [OpenAPI contract](auth-v1.openapi.yaml) for integration and the [staging runbook](../setup/AUTH_STAGING.md) for environment configuration and acceptance.

## Native Flutter authentication

The official app sends credentials directly to the configured FanVerse HTTPS issuer. It uses the same Identity account, OpenIddict issuer and `/v1/me` profile as browser sign-in. The native sign-in is the restricted DEC-04 custom grant; it requires no browser or embedded client secret. See [ADR-007](../architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter).

For the new Flutter client use `application/x-www-form-urlencoded` (URL-encode each value):

| Route | Form request | Success |
| --- | --- | --- |
| `POST /connect/token` | `client_id=fanverse-mobile`, `grant_type=urn:fanverse:grant-type:mobile-login`, `email`, `password`, `scope=offline_access` | `200` with `access_token`, `refresh_token`, `token_type`, `expires_in` in seconds. |
| `POST /connect/token` | `client_id=fanverse-mobile`, `grant_type=refresh_token`, `refresh_token` | `200` with replacement credentials; the original absolute refresh deadline is retained. |
| `POST /connect/revoke` | `client_id=fanverse-mobile`, `token` (refresh token), `token_type_hint=refresh_token` | `200` after closing the grant, also for already inactive or unknown tokens. |

Treat token strings as opaque and send only the access token in `Authorization: Bearer <access_token>` to the configured API origin. The mobile grant does not return an ID token or set a browser cookie. Invalid credentials or an ineligible account return `400` with the generic OAuth `invalid_grant` error. Invalid client, grant, scope and malformed requests use OAuth errors. A rate limit returns `429` with `Retry-After`; oversized token requests return `413`. A transient error may leave the result uncertain. Never log credentials or complete token responses.

The JSON account APIs remain as follows:

| Route | JSON request | Success |
| --- | --- | --- |
| `POST /v1/auth/sessions/revoke-all` | Current mobile access bearer plus `password` | `204` after revoking all account grants/sessions and rotating the Security Stamp. |
| `POST /v1/auth/registration/request` | `email` | Generic `202`. Show the check-email screen. |
| `POST /v1/auth/registration/complete` | `proof`, chosen `password` | `204`. Return to native sign-in. |
| `POST /v1/auth/password-recovery/request` | `email` | Generic `202`. Show the check-email screen. |
| `POST /v1/auth/password-recovery/complete` | Proof-bound `userId`, `proof`, and `newPassword` | `204`. Clear the old credentials and require fresh native sign-in. |

Access has a 15-minute lifetime and refresh has a fixed 14-day window after initial sign-in. Use a single in-flight refresh operation and atomically save its replacement credentials. An expired, revoked or replayed refresh is rejected with an OAuth error; on a lost or ambiguous refresh response, ask the user to sign in again. Keep refresh credentials in OS-backed storage. Stop authenticated work and refresh locally when signing out. If revocation is offline or returns a server error, distinguish local sign-out from unconfirmed server revocation. Erase active credentials and ignore late refresh responses. An explicitly retained revoke-only retry value must be securely bounded and must never resume the session.

The deprecated `/v1/auth/sessions`, `/v1/auth/sessions/refresh` and `/v1/auth/sessions/revoke` JSON endpoints remain behind the legacy issuance/validation switches during a controlled transition. Existing clients can use them only while enabled. New Flutter clients must use `/connect/token` and `/connect/revoke`; the old opaque token response uses different JSON field names. See the [transition plan](../../specs/007-mobile-openiddict/plan.md#phase-6--controlled-cutover-and-retirement).

Mobile email links open the matching Flutter screen through verified HTTPS link association. A browser or scanner that opens one of those links receives generic instructions. Only the app's explicit completion POST uses the proof. Treat email proofs and token responses as sensitive and exclude them from logs, analytics and crash reports. [Mobile specification](../../specs/007-mobile-openiddict/spec.md) · [OpenAPI](auth-v1.openapi.yaml)

## Browser sign-in and token renewal

Registered web clients use the OpenIddict flow below. The official Flutter app uses the native API above. The Development examples use a registered test client that can also exercise OIDC refresh.

Start the authorization request in the system browser using the client's registered callback, a fresh state value, and an S256 code challenge. The browser returns to the callback with a code and the original state after sign-in. The client checks state before exchanging the code and keeps the PKCE verifier until the exchange finishes.

FanVerse's page opens in the browser session. ASP.NET Core Identity verifies the email and password there and issues the browser cookie. The registered OIDC client receives the code at its callback, exchanges it for tokens, and presents the access token to the API. [RFC 8252 §§4–6](https://datatracker.ietf.org/doc/html/rfc8252#section-4)

```http
GET /connect/authorize?client_id=fanverse-local&response_type=code&redirect_uri=http%3A%2F%2F127.0.0.1%3A7777%2Fcallback&scope=openid%20offline_access&state=<state>&code_challenge=<pkce_challenge>&code_challenge_method=S256 HTTP/1.1
Host: localhost:7274
```

```http
POST /connect/token HTTP/1.1
Host: localhost:7274
Content-Type: application/x-www-form-urlencoded

grant_type=authorization_code&client_id=fanverse-local&redirect_uri=http%3A%2F%2F127.0.0.1%3A7777%2Fcallback&code=<authorization_code>&code_verifier=<pkce_verifier>
```

The access token is valid for 15 minutes. An eligible native client that requests `offline_access` can renew through the same token endpoint within a fixed 14-day window. Each successful renewal returns a replacement pair. Serialize refresh calls and store the returned pair together.

```http
POST /connect/token HTTP/1.1
Host: localhost:7274
Content-Type: application/x-www-form-urlencoded

grant_type=refresh_token&client_id=fanverse-local&refresh_token=<current_refresh_token>
```

An `invalid_grant` response from refresh requires a fresh authorization. The client should use platform-backed secure storage for its tokens and serialize refresh and logout so both operations work with a consistent token set. The backend checks the signing credentials, configured issuer, token lifetime, `fanverse-api` audience, and persisted authorization. These examples use the Development client. [Auth contract and verification](../../specs/001-auth-foundation/plan.md)

## Account registration

When enabled, the browser login links to `/account/register`. The first form accepts an email. FanVerse sends an expiring link to that address through authenticated STARTTLS SMTP. The proof is valid for 30 minutes. Opening the link displays the password form. The antiforgery-protected submission verifies the same proof and creates an unprivileged Identity account with a confirmed email. The user returns to the originating app to sign in through a fresh authorization request when needed.

Requests for new and existing email addresses have the same public confirmation. Duplicate account submissions preserve the existing password and roles. Invalid or expired proof returns `400`, the per-IP registration limits can produce `429`, and a detected delivery failure returns a retryable `503`. The production deployment must omit verification links and their query strings from access logs. [Registration configuration and delivery](../setup/AUTH_STAGING.md#environment-configuration)

## Recover an account

When recovery is enabled, the sign-in page links to `/account/forgot-password`. A well-formed email submission shows a generic confirmation. Eligible accounts receive a 30-minute link to `/account/reset-password` on the HTTPS issuer. Opening that page leaves the password and sessions unchanged. The user enters and confirms a new password in the browser.

A successful reset invalidates outstanding links and ends the account's existing web grants and mobile sessions. Subsequent web authorization with a stale cookie asks the user to sign in. Existing access and refresh credentials are rejected after the reset commits. An API request that already passed authorization may finish. The official app goes back to native sign-in.

A malformed submission, invalid or expired proof, or failed antiforgery check returns `400`. A per-IP limit returns `429`. If the recovery request queue or password update is temporarily unavailable, the browser can show `503` and let the user retry. If mail does not arrive, request the link again. [Recovery specification](../../specs/005-account-recovery/spec.md) · [Staging configuration](../setup/AUTH_STAGING.md#account-recovery)

## Revoke an OpenIddict grant

A registered client with revocation permission sends a refresh token or an access token issued to that client.

```http
POST /connect/revoke HTTP/1.1
Host: localhost:7274
Content-Type: application/x-www-form-urlencoded

client_id=fanverse-local&token=<session_token>
```

Once revocation commits, new API requests and token renewals for that grant are denied. The account's other grants stay usable. HTTP 200 also covers an invalid or previously revoked token and an otherwise valid token presented by the wrong client. A server error means the client cannot assume revocation succeeded. The browser cookie has a separate end-session flow.

## End the browser session

Open `/connect/logout` in the system browser. Include the registered client ID, a registered post-logout callback, and a fresh state value when the app needs a callback. The client can also pass its ID token as `id_token_hint`. The server displays a confirmation page. Submitting the form clears the Identity cookie and returns state to the registered callback. A standalone browser visit ends at FanVerse's signed-out page.

```http
GET /connect/logout?client_id=fanverse-local&post_logout_redirect_uri=http%3A%2F%2F127.0.0.1%3A7777%2Fsigned-out&state=<logout_state> HTTP/1.1
Host: localhost:7274
```

When an OIDC client needs to close its own grant as well as the browser cookie, verify the logout callback state and call `POST /connect/revoke` with its grant credential. Closing the form before confirmation leaves the browser session active. The official Flutter app also uses `/connect/revoke` for its own session and can revoke all account sessions through the account-wide endpoint.

```mermaid
sequenceDiagram
    participant Client as Web client
    participant Browser as Browser
    participant API as FanVerse
    Client->>Browser: Open the end-session URL
    Browser->>API: GET /connect/logout
    API-->>Browser: Show confirmation
    alt User confirms
        Browser->>API: POST the confirmation form
        API-->>Browser: Clear Identity cookie and return to registered callback
        Browser-->>Client: Deliver callback state
        opt Client also ends its API grant
            Client->>API: POST /connect/revoke with grant credential
            API-->>Client: Confirm request
        end
    else User cancels
        Browser-->>Client: Browser session remains active
    end
```

[Flutter session sequences](../../specs/006-flutter-auth/architecture-review.md#8-sequence-diagrams) · [Logout and refresh verification](../../specs/004-account-lifecycle/verification.md)

## Version 1 profile

| Method and path | Authentication | Response |
| --- | --- | --- |
| `GET /v1/me` | FanVerse API Bearer access token | `200` with the current account's profile. `401` for invalid credentials or an unavailable account. |
| `PATCH /v1/me` | FanVerse API Bearer access token | `200` with the saved profile, `400` for invalid input, `401` for invalid credentials or an unavailable account, or `415` for an unsupported content type. |

```http
GET /v1/me HTTP/1.1
Host: localhost:7274
Authorization: Bearer <access_token>
```

```http
PATCH /v1/me HTTP/1.1
Host: localhost:7274
Authorization: Bearer <access_token>
Content-Type: application/json

{"displayName":"Fan One","locale":"ar"}
```

Successful GET and PATCH responses use the same shape.

```json
{
  "userId": "34a73b6c-4226-43a6-93a4-e8d98337fd04",
  "displayName": "Fan One",
  "locale": "ar"
}
```

`userId` comes from the validated Bearer subject. The example ID is fictional. Unset profile properties appear as `null`.

Send at least one editable field as a string. Omitted fields keep their stored values. Display names are trimmed and must have 1–100 characters after trimming. Supported locales are `ar` and `en`. An explicit `null`, an unexpected property such as `userId` or `roles`, and invalid field values produce a validation response with status `400` and leave the profile unchanged.

The development OpenAPI document at `/openapi/v1.json` contains both profile operations, their response schemas, and the Bearer security requirement. Read issuance and renewal details in the [authentication plan](../../specs/001-auth-foundation/plan.md#refresh-http-contract).

## Errors and authorization boundaries

| Context | Client handling |
| --- | --- |
| Protected API returns `401` | Treat the access token as unusable. Attempt one serialized refresh if the session still has an eligible refresh token. On `invalid_grant`, sign in again. |
| Token request returns `400` | Read the OAuth `error` field. For example, a missing PKCE verifier returns `invalid_request` and a mismatched verifier returns `invalid_grant`. |
| Profile PATCH returns `400` | Read the validation problem's `errors` object. None of the submitted fields were saved. |
| Revocation returns `500` | The server could not confirm revocation. Surface the retry state. |

The profile operations apply an owner boundary to every signed-in account. A fresh session retains the same internal `userId`. Browser auth routes and discovery are reachable before sign-in. Private profile data requires a FanVerse API Bearer token. [Profile specification](../../specs/002-user-profile/spec.md) · [Verification evidence](../../specs/004-account-lifecycle/verification.md)

The API also registers `OrganizationStaffWebBearer` for staff routes that opt in. It requires an OpenIddict access token. The organization permission handler checks the actor's active role in the organization that owns the resource. The policy is exercised on a test-only route. OpenAPI lists the implemented product routes. [Staff policy and Flutter credentials](../../specs/003-role-authorization/spec.md#staff-and-flutter-credentials)
