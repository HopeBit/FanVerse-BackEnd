# Authentication and profile verification

This record covers the working tree with email-first registration and the local refresh and logout commits. The app flow remains system browser, Authorization Code with PKCE S256, and Bearer tokens for product endpoints. The [Auth guide](../../docs/api/sprint-01.md) and [OpenAPI v1](../../docs/api/auth-v1.openapi.yaml) describe the implemented contract.

## Local evidence

The Release run on an isolated PostgreSQL 17 service passed **35 tests, 0 failures, 0 skipped**. The fixture creates a unique database for each integration case from the EF model.

| Area | Verified behavior | Evidence |
|---|---|---|
| Sign-in and tokens | Browser sign-in and code exchange issue access accepted by the API. Missing or mismatched PKCE verifiers produce OAuth errors without issuing tokens. API requests with missing or expired credentials, the wrong issuer or audience, or an untrusted signature return `401`. | [Refresh and exchange](../../tests/FanVerse.IntegrationTests/RefreshTokenTests.cs) · [Profile bearer validation](../../tests/FanVerse.IntegrationTests/CurrentUserProfileTests.cs) |
| Refresh and account eligibility | The replacement refresh token inherits the fixed deadline. Replay, expired grants and ineligible accounts are rejected. Revocation and exchange tests cover concurrent refresh, invalid account state, and database write failures. | [Refresh and revocation](../../tests/FanVerse.IntegrationTests/RefreshTokenTests.cs) · `48865a9` |
| Browser and app logout | Browser sign-out requires a valid confirmation POST and a validated redirect. Revoking the app grant denies later API and refresh requests from the affected grant. Another session stays usable. | [Logout](../../tests/FanVerse.IntegrationTests/LogoutTests.cs) · [Refresh and revocation](../../tests/FanVerse.IntegrationTests/RefreshTokenTests.cs) · `7358a74` |
| Profile and stable ID | Two accounts stay isolated. The same account's ID and preferences are returned with a fresh token. Invalid PATCH requests leave stored fields intact. Distinct concurrent field updates persist. | [Profile contract and ownership tests](../../tests/FanVerse.IntegrationTests/CurrentUserProfileTests.cs) · [Profile field migration](../../src/FanVerse.Infrastructure/Persistence/Migrations/20261121141446_AddUserProfile.cs) |
| Registration | A captured verification email leads to password selection, account creation, sign-in and profile access. Existing credentials survive duplicate requests. Tests cover request limits and failure when the SMTP fixture does not offer STARTTLS. | [Delivery](../../tests/FanVerse.IntegrationTests/RegistrationDeliveryTests.cs) · [Rate limiting](../../tests/FanVerse.IntegrationTests/RegistrationRateLimitTests.cs) · [Account creation](../../tests/FanVerse.IntegrationTests/IdentityAccountCreatorTests.cs) |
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

## Sprint 02 acceptance still required

| Task | Remaining evidence or decision |
|---|---|
| [BE-01](https://app.clickup.com/t/z8rctey0xd) | Tech Lead review of the implemented OIDC sign-in contract. Verify the deployed issuer and agreed login callback with the actual Flutter client. |
| [BE-02](https://app.clickup.com/t/z8rctey0xe) | Product confirmation of `displayName` and `locale` for this sprint. The SRS also lists fan interests and preferred team. A wider profile contract needs reviewed fields and identifiers. |
| [BE-04](https://app.clickup.com/t/z8rctey0xh) | Tech Lead and mobile review of browser logout, secure token storage, cancellation and revocation retry. Attach device evidence for the agreed behavior. |
| [BE-05](https://app.clickup.com/t/z8rctey0xj) | Hosted CI with the updated workflow, deployed staging issuer, and real SMTP plus Android/iOS smoke evidence. GitHub did not list a staging environment or deployment at review time. Follow the [staging runbook](../../docs/setup/AUTH_STAGING.md). |

Real provider delivery, deployed callbacks, the hosted CI workflow in this change, and migration rollout are **NOT RUN**. Tenant authorization is tracked separately in [BE-03](https://app.clickup.com/t/z8rctey0xg).
