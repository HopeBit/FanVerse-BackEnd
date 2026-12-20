# Authentication and profile verification

This record includes the current backend handoff and historical browser lifecycle verification. The web uses Authorization Code with PKCE S256 through OpenIddict. The official Flutter app uses first-party HTTPS sessions and the same Identity accounts. The [Auth guide](../../docs/api/sprint-01.md) and [OpenAPI v1](../../docs/api/auth-v1.openapi.yaml) describe both flows.

## Sprint 02 backend handoff

The 28 November 2026 local run covers the working tree based on `561928b`, including mobile sessions, account recovery, organization authorization and the mobile login rate-limiter lifetime correction. The full Release suite passed **96 tests, 0 failures, 0 skipped** using HTTPS and a disposable PostgreSQL 17 fixture. TRX counters record 96 executed tests. The local report is saved at `artifacts/sprint-02-backend-handoff/backend.trx`.

| ClickUp task | Backend deliverable and evidence |
|---|---|
| [BE-01 Complete JWT Authentication API](https://app.clickup.com/t/z8rctey0xd) | Registered web client callback and Authorization Code + PKCE, token exchange and `401` for missing or invalid bearer credentials. Callbacks in the web contract belong to the registered OIDC client. Flutter signs in directly using `POST /v1/auth/sessions`. [Request examples](../../docs/api/sprint-01.md#browser-sign-in-and-token-renewal) · [Web exchange tests](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/RefreshTokenTests.cs) · [Flutter session tests](../../tests/FanVerse.IntegrationTests/Features/Authentication/Mobile/Sessions/MobileSessionTests.cs) |
| [BE-02 Complete Profile API & Stable FanVerse User ID](https://app.clickup.com/t/z8rctey0xe) | `GET/PATCH /v1/me`, stable internal GUID across sessions and channels, validation of `displayName` and `locale`, and two-account isolation. Favorite team and interests remain deferred. [Example requests](../../docs/api/sprint-01.md#version-1-profile) · [Profile tests](../../tests/FanVerse.IntegrationTests/Features/Profiles/CurrentUserProfileTests.cs) · [Profile migration evidence](../002-user-profile/verification.md) |
| [BE-03 Validate RBAC & Organization Isolation](https://app.clickup.com/t/z8rctey0xg) | The backend handoff covers organization memberships and the reusable staff policy. Isolation and revocation were verified through a test-only route. Product-route acceptance depends on the respective resource features. [BE-03 evidence](../003-role-authorization/verification.md#phase-3-staff-policy-foundation) |
| [BE-04 Define Logout, Token Expiry & Session Strategy](https://app.clickup.com/t/z8rctey0xh) | Expiry, rotation, replay, revocation and browser cookie sign-out are documented and tested. The web sequence shows cookie sign-out and grant revocation. The Flutter handoff describes secure storage, renewal and offline sign-out behavior. [Browser logout sequence](../../docs/api/sprint-01.md#end-the-browser-session) · [Flutter handoff](../006-flutter-auth/login-profile-handoff.md) · [Browser logout tests](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/LogoutTests.cs) |
| [BE-05 Publish OpenAPI Contract, Staging Endpoint & Auth Tests](https://app.clickup.com/t/z8rctey0xj) | The current versioned contract validates and its examples and automated verification are ready for handoff. The earlier published artifact and CI run cover `561928b`. [OpenAPI v1](../../docs/api/auth-v1.openapi.yaml) · [CI run](https://github.com/HopeBit/FanVerse-BackEnd/actions/runs/45629870751) · [Published artifact](https://github.com/HopeBit/FanVerse-BackEnd/actions/runs/45629870751/artifacts/15029479482) |

The current working tree has local evidence. Hosted CI and publication of the updated contract require publishing this revision. Staging and physical-device acceptance are outside this local run. Tech Lead review is tracked under [TL-01 Review JWT Security, RBAC & API Integration Contract](https://app.clickup.com/t/z8rctey0y7).

### Current verification commands

| Command | Result |
|---|---|
| `dotnet tool restore`, `dotnet tool run dotnet-ef -- --version`, and `dotnet restore FanVerse.slnx` with `CI=true` | Passed. The repo-local EF tool is `10.0.14`. |
| `dotnet build FanVerse.slnx --configuration Release --no-restore` | Passed with the existing `AV0014` warning for the browser authorization controller. |
| `dotnet test FanVerse.slnx --configuration Release --no-build --logger 'trx;LogFileName=backend.trx' --results-directory <temp-results>` | Passed 96, failed 0, skipped 0. `FANVERSE_AUTH_TEST_CONNECTION` pointed to the disposable PostgreSQL 17 fixture on loopback. |
| `dotnet tool run dotnet-ef -- migrations has-pending-model-changes --project src/FanVerse.Infrastructure --startup-project src/FanVerse.Api --context ApplicationDbContext --configuration Release --no-build` | Passed in `Development` after resolving the mobile login rate-limiter dependency lifetime. Identity normalization is resolved at request scope and the limiter keeps its shared counters. The EF CLI reported the existing tool/runtime version warning. |
| `python -m openapi_spec_validator docs/api/auth-v1.openapi.yaml` | Passed with `openapi-spec-validator` `0.7.2`. |
| `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore`, `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore`, `git -c core.safecrlf=false diff --check` and `git -c core.safecrlf=false diff --cached --check` | Passed. The configured NuGet source reported no known vulnerable packages. |
| `trivy fs --scanners secret --skip-dirs .git --skip-dirs '**/bin' --skip-dirs '**/obj' --exit-code 1 --format json --output /results/secret-scan.json /workspace` | Passed with zero findings in the local scan. Trivy `0.70.0` ran in Docker with a read-only workspace mount. The hosted scan for this revision is pending. |

## Historical browser lifecycle evidence

The Release run on an isolated PostgreSQL 17 service passed **35 tests, 0 failures, 0 skipped**. The fixture creates a unique database for each integration case from the EF model.

| Area | Verified behavior | Evidence |
|---|---|---|
| Sign-in and tokens | Browser sign-in and code exchange issue access accepted by the API. Missing or mismatched PKCE verifiers produce OAuth errors without issuing tokens. API requests with missing or expired credentials, the wrong issuer or audience, or an untrusted signature return `401`. | [Refresh and exchange](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/RefreshTokenTests.cs) · [Profile bearer validation](../../tests/FanVerse.IntegrationTests/Features/Profiles/CurrentUserProfileTests.cs) |
| Refresh and account eligibility | The replacement refresh token inherits the fixed deadline. Replay, expired grants and ineligible accounts are rejected. Revocation and exchange tests cover concurrent refresh, invalid account state, and database write failures. | [Refresh and revocation](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/RefreshTokenTests.cs) · `48865a9` |
| Browser and app logout | Browser sign-out requires a valid confirmation POST and a validated redirect. Revoking the app grant denies later API and refresh requests from the affected grant. Another session stays usable. | [Logout](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/LogoutTests.cs) · [Refresh and revocation](../../tests/FanVerse.IntegrationTests/Features/Authentication/Browser/Sessions/RefreshTokenTests.cs) · `7358a74` |
| Profile and stable ID | Two accounts stay isolated. The same account's ID and preferences are returned with a fresh token. Invalid PATCH requests leave stored fields intact. Distinct concurrent field updates persist. | [Profile contract and ownership tests](../../tests/FanVerse.IntegrationTests/Features/Profiles/CurrentUserProfileTests.cs) · [Profile field migration](../../src/FanVerse.Infrastructure/Persistence/Migrations/20261121141446_AddUserProfile.cs) |
| Registration | A captured verification email leads to password selection, account creation, sign-in and profile access. Existing credentials survive duplicate requests. Tests cover request limits and failure when the SMTP fixture does not offer STARTTLS. | [Delivery](../../tests/FanVerse.IntegrationTests/Features/Authentication/Registration/RegistrationDeliveryTests.cs) · [Rate limiting](../../tests/FanVerse.IntegrationTests/Features/Authentication/Registration/RegistrationRateLimitTests.cs) · [Account creation](../../tests/FanVerse.IntegrationTests/Features/Authentication/Registration/IdentityAccountCreatorTests.cs) |
| Production-mode startup | A local HTTPS instance with temporary signing, encryption and Data Protection certificates served issuer metadata and the antiforgery-protected registration form. A request without an access token received `401`. The key ring wrote an encrypted key to disk. | Loopback smoke run using temporary certificates and a local trust anchor |

### Verification commands

| Command | Result |
|---|---|
| `dotnet restore FanVerse.slnx` and `dotnet tool restore` | Passed. |
| `dotnet build FanVerse.slnx --configuration Release --no-restore` | Passed. |
| `dotnet test FanVerse.slnx --configuration Release --no-build --logger "trx;LogFileName=auth.trx" --results-directory <temp-results>` | Passed on `postgres:17-alpine` with `FANVERSE_AUTH_TEST_CONNECTION` scoped to the test shell. The TRX skip check passed on the result and rejected a fixture containing a skip. |
| `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` | Passed. |
| `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore` | NuGet reported no known vulnerable packages from the configured source. |
| `dotnet tool run dotnet-ef migrations script --idempotent --project src/FanVerse.Infrastructure --startup-project src/FanVerse.Api --configuration Release --no-build --output <temp-schema.sql>` | Generated SQL including `AddUserProfile`. A design-time connection string was supplied. EF CLI 10.0.14 warned that the runtime is 10.0.15. No migration was applied. |
| `git diff --check` and `git diff --cached --check` | Passed. |

The OpenAPI 3.1 document passed schema validation. The Actions workflow was loaded as YAML and its TRX gate was checked locally with both passing and skipped test counters.

## Deployment and external acceptance

| Task | Remaining evidence or decision |
|---|---|
| [BE-01 Complete JWT Authentication API](https://app.clickup.com/t/z8rctey0xd) | Verify the deployed issuer and registered callback with the web OIDC client. The Flutter app's first-party sign-in acceptance uses the session API. |
| [BE-02 Complete Profile API & Stable FanVerse User ID](https://app.clickup.com/t/z8rctey0xe) | The backend delivery scope is `displayName` and `locale`. The Sprint 01 profile task calls for Product acceptance of the delivered scope. [Profile scope](../002-user-profile/spec.md#sprint-02-profile-acceptance) |
| [BE-04 Define Logout, Token Expiry & Session Strategy](https://app.clickup.com/t/z8rctey0xh) | Tech Lead review and Flutter device evidence for secure storage, cancellation and revocation retry. |
| [BE-05 Publish OpenAPI Contract, Staging Endpoint & Auth Tests](https://app.clickup.com/t/z8rctey0xj) | Hosted CI and the artifact for the published revision, then staged HTTPS, real SMTP and Android/iOS smoke evidence. [Staging runbook](../../docs/setup/AUTH_STAGING.md) |

Real provider delivery, deployed callbacks, hosted CI for the current working tree, and shared-environment migration rollout are **NOT RUN**.
