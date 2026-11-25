# FanVerse Sprint 01 backend API

Product routes use a URL version segment. OAuth and OpenID Connect protocol routes use their discovery paths under the configured HTTPS issuer. The OpenIddict issuer metadata is available at `/.well-known/openid-configuration`.

## Sign-in and token renewal

Start the authorization request in the system browser using the client's registered callback, a fresh state value, and an S256 code challenge. The browser returns to the callback with a code and the original state after sign-in. The client checks state before exchanging the code and keeps the PKCE verifier until the exchange finishes.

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

An `invalid_grant` response requires a fresh authorization. These examples use the Development client. [Auth contract and verification](../../specs/001-auth-foundation/plan.md)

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

## Profile and authorization deliverables

The profile operations apply an owner boundary to every signed-in account. The profile integration test rejected attempts to change another account or set a role through PATCH. [Profile specification](../../specs/002-user-profile/spec.md), [Profile verification](../../specs/002-user-profile/verification.md)

The role identifiers are available in the Application project for later use. Tenant and privileged operations have a separate permission proposal. [Role definitions](../../src/FanVerse.Application/Authorization/FanVerseRoles.cs), [Role and organization specification](../../specs/003-role-authorization/spec.md)

The Release suite passed 20 tests over HTTPS and disposable PostgreSQL. The profile verification page lists the reproduction command, data setup, and migration review. [Publish API documentation and authentication tests](https://app.clickup.com/t/z8rcteumrt)
