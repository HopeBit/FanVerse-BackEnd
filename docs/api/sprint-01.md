# FanVerse authentication and profile API v1

Product routes use a URL version segment. OAuth and OpenID Connect protocol routes use their discovery paths under the configured HTTPS issuer. The OpenIddict issuer metadata is available at `/.well-known/openid-configuration`. Use the [OpenAPI contract](auth-v1.openapi.yaml) for integration and the [staging runbook](../setup/AUTH_STAGING.md) for environment configuration and acceptance.

## Sign-in and token renewal

Start the authorization request in the system browser using the client's registered callback, a fresh state value, and an S256 code challenge. The browser returns to the callback with a code and the original state after sign-in. The client checks state before exchanging the code and keeps the PKCE verifier until the exchange finishes.

FanVerse's page opens in the operating system's browser session. ASP.NET Core Identity reads the email and password there and issues its browser cookie. Flutter receives the authorization code at its registered callback, exchanges it for tokens, and presents the access token to the API. A system browser session keeps FanVerse's credentials and cookies outside Flutter's UI and follows the native-app OAuth recommendation. [RFC 8252 §§4–6](https://datatracker.ietf.org/doc/html/rfc8252#section-4)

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

## Revoke the current app session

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

For sign-out from both the browser and the mobile app, wait for confirmation in the browser, verify state in the callback, and call `POST /connect/revoke` before removing the app's tokens. Refresh the Development client registration to provision the logout permission and loopback callback. Production app callbacks must be registered for their respective clients.

Closing the browser before confirmation leaves app credentials usable. If the user already confirmed and revocation fails, the app cannot infer the grant was revoked. Suggested Flutter behavior is to show a retry state, retain the session credential needed for that retry in secure storage, and prevent automatic refresh during logout. The mobile team and Tech Lead own acceptance of this failure behavior.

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
