# Flutter sign-in and profile handoff

**Status** Backend handoff for the native authentication API. Physical-device acceptance is tracked in the [verification checklist](verification.md). [Mobile API guide](../../docs/api/sprint-01.md#native-flutter-authentication) · [OpenAPI](../../docs/api/auth-v1.openapi.yaml)

## Signed-in screen behavior

| Event | Flutter behavior |
| --- | --- |
| Sign-in pressed | Submit the native Flutter email and password form to the approved FanVerse HTTPS endpoint. Disable duplicate attempts while it is pending. |
| Authentication succeeds | Put the approved session credentials in platform-protected storage. Call `GET /v1/me` with the access credential and open the signed-in area after `200`. |
| Credentials rejected | Flutter shows a generic credentials error and allows a new attempt. |
| User cancels before completing | Return to the signed-out screen. A late result from the cancelled attempt must not navigate into authenticated screens. |
| Profile returns `401` | If an active session can refresh, await a single shared refresh and repeat the safe profile read once. A rejected or uncertain refresh requires sign-in. |
| Network or API temporarily unavailable | Show an explicit retry. If authentication already succeeded, retry the profile read using the current access token. |

## Existing profile contract

Send `Authorization: Bearer <access-token>` to `GET /v1/me`. The server derives ownership from the verified identity. The request takes no account identifier. The existing API returns the stable internal account ID with a nullable display name and locale.

```json
{
  "userId": "34a73b6c-4226-43a6-93a4-e8d98337fd04",
  "displayName": null,
  "locale": "ar"
}
```

A `200` with null preferences still represents a valid account. An ID token, refresh credential or browser cookie is unusable as the protected API access credential. [Profile contract](../../docs/api/sprint-01.md#version-1-profile) · [Existing validation scheme](../../src/FanVerse.Api/Features/Profiles/MeController.cs#L14)

## Direct mobile client handoff

| Input | Setup |
| --- | --- |
| Environment | Use the exact FanVerse HTTPS API base URL for the target environment. |
| Sign-in | Send `POST /v1/auth/sessions` with `email` and `password`. The backend verifies Identity eligibility and binds the session to the existing account ID. |
| Profile | Send the returned access credential to `/v1/me`. The API validates it before resolving the internal account ID. |
| Email links | Allow-list `/mobile/account/register/complete` and `/mobile/account/reset-password` on the configured HTTPS issuer. Extract only the expected query fields. Display the native password form, then POST the proof through the matching versioned API. Opening the URL is read-only. |
| Storage and renewal | Store refresh and expiry metadata using platform-backed storage, keep access in memory where practical, and persist replacements atomically. An ambiguous rotation result requires sign-in. |
| Logout | Confirm locally. Pause refresh and new authenticated work. A server `204` confirms current-device revocation. Account-wide logout additionally asks for the current password. |

The native app is a public client. Omit passwords and session credentials from logs, crash reports and analytics. [OAuth guidance for public clients](https://www.rfc-editor.org/rfc/rfc8252.html#section-8.5)

The GitHub mobile repository had size zero during the backend implementation check. Record the runnable app revision, package/bundle identifiers and environment host when collecting device evidence. [Flutter repository](https://github.com/HopeBit/FanVerse-Mobile)

## Acceptance checks

| Case | Expected evidence |
| --- | --- |
| Valid credentials and profile | The Flutter screen reaches an existing test account's profile. Web and Flutter return the same `userId`. A profile with null preferences remains usable. |
| Account eligibility | Wrong password, absent account, locked account and unconfirmed email do not create a usable session. Public failure copy does not disclose which case occurred. |
| Credential validation | No token, an expired or invalid token, or a credential of the wrong type receives `401`. A second account cannot select the first account's profile. |
| Interrupted UI flow | Double-tap sign-in, cancel, lose network after sign-in, and retry the profile read. Each path shows the expected UI state. |
| Native path | On Android and iOS, complete sign-in and profile access from Flutter forms using direct HTTPS calls. Verify logging and analytics exclude token responses and passwords. |

## Backend baseline evidence

The OpenIddict handoff run passed **13 tests, 0 failed, 0 skipped** over HTTPS and isolated PostgreSQL 17. The new regression test verified that an unregistered redirect returns `400` without a redirect after browser sign-in. The run also covered valid sign-in and profile access, rejected PKCE, stale browser cookies, refresh rotation, app grant revocation, and browser logout. [Auth tests](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/RefreshTokenTests.cs) · [Logout tests](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/LogoutTests.cs) · [Profile tests](../../tests/FanVerse.IntegrationTests/Features/Profiles/CurrentUserProfileTests.cs)

Set `FANVERSE_AUTH_TEST_CONNECTION` to an isolated PostgreSQL 17 server. The Release build, whitespace check and Git diff check also passed.

```powershell
dotnet build FanVerse.slnx --configuration Release --no-restore
dotnet test FanVerse.slnx --configuration Release --no-build --filter 'FullyQualifiedName~Authorize_WithUnregisteredRedirect|FullyQualifiedName~Profile_RequiresAnExistingAccount|FullyQualifiedName~Registration_WhenEmailIsVerified|FullyQualifiedName~Exchange_WhenPkceVerifier|FullyQualifiedName~Authorize_WhenBrowserStampIsStale|FullyQualifiedName~Refresh_RotatesOnce|FullyQualifiedName~Logout_WhenBrowserConfirms|FullyQualifiedName~Revoke_ClosesOnlyThePresentedGrant' --logger 'trx;LogFileName=openiddict-handoff.trx'
dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore
git diff --check
```

Android and iOS acceptance is **NOT RUN**. The baseline covers the existing OpenIddict browser contract. Direct mobile sign-in and access validation need their own verification after the session design is approved.
