# Flutter authentication verification checklist

## Phase 0 · Requirement and design

- [x] Record the team acceptance reported by the backend developer and reference the accepted `FR-IAM-01` amendment.
- [x] Document shared account identity, the separate credential validators, staged delivery and production gates.

## Phase 1 · Native sign-in and profile

- [x] Add gated native issuance, hashed mobile credentials and credential-specific profile admission.
- [x] Generate the additive mobile schema migration.
- [x] Verify TLS requests, a shared web/mobile profile, ownership, login limits, eligibility and wrong-purpose tokens on PostgreSQL.

Release build and HTTPS/PostgreSQL 17 run passed 46 tests, with 0 failures and 0 skips. An earlier run exposed two fixture teardown timeouts. Cleanup now follows the existing disposable-server fixture, and the rerun passed. Command: `dotnet test FanVerse.slnx --configuration Release --no-restore --logger 'trx;LogFileName=verification.trx' --results-directory <temp-dir>`.

## Phase 2 · Refresh and current-device sign-out

- [x] Verify single spend, fixed expiry, replay handling, rollback after successor write failure and logout/refresh ordering.

Scoped Release HTTPS/PostgreSQL run passed 10 mobile integration tests, 0 failed, 0 skipped. PostgreSQL microsecond precision is applied before issuance so clients see the same absolute deadline after rotation. Command: `dotnet test FanVerse.slnx --configuration Release --no-restore --filter 'FullyQualifiedName~MobileSessionTests' --logger 'trx;LogFileName=verification.trx' --results-directory <temp-dir>`.

## Phase 3 · Account-wide invalidation

- [x] Verify atomic password recovery and cross-channel invalidation, including rollback, an in-flight refresh, and isolation from other accounts.
- [x] Verify account-wide logout requires mobile access and current-password confirmation.

Scoped Release HTTPS/PostgreSQL run passed 44 tests, 0 failed, 0 skipped. Command: `dotnet test FanVerse.slnx --configuration Release --no-restore --filter 'FullyQualifiedName~MobileSessionTests|FullyQualifiedName~PasswordRecoveryTests|FullyQualifiedName~RefreshTokenTests' --logger 'trx;LogFileName=verification.trx' --results-directory <temp-dir>`.

## Phase 4 · Mobile registration and recovery

- [x] Verify the native request/complete API and safe link behavior, including cross-device HTTP clients, duplicate signup, expired proofs and shared-account reset.
- [ ] Verify release-signed Android App Links and iOS Universal Links in the Flutter app.

Scoped Release HTTPS/PostgreSQL run with captured mail passed 11 tests, 0 failed, 0 skipped. Command: `dotnet test FanVerse.slnx --configuration Release --no-restore --filter 'FullyQualifiedName~PasswordRecoveryTests|FullyQualifiedName~RegistrationDeliveryTests|FullyQualifiedName~RegistrationRateLimitTests' --logger 'trx;LogFileName=verification.trx' --results-directory <temp-dir>`. The checked GitHub repository `HopeBit/FanVerse-Mobile` reports size zero. A runnable Flutter revision and signing identities are needed for device acceptance.

## Phase 5 · Staging and rollout

- [x] Run Release build and the full HTTPS/PostgreSQL 17 suite. 57 passed, 0 failed, 0 skipped.
- [x] Verify EF model matches the migration snapshot.
- [x] Rehearse the fresh migration, upgrade and rollback on isolated PostgreSQL 17. Confirm the existing Identity GUID, profile and locale remain. Confirm duplicate active refreshes and wrong-sized digests are rejected.
- [x] Run whitespace and package vulnerability checks.
- [x] Validate the OpenAPI 3.1 contract and check local documentation references.
- [ ] Verify the real staging upgrade, two-replica revocation, trusted HTTPS edge, shared ingress limits, shared Data Protection ring and real SMTP.
- [ ] Verify the release Flutter build on Android and iOS, including platform storage, link association and network interruption behavior.

| Command | Outcome |
| --- | --- |
| `dotnet test FanVerse.slnx --configuration Release --no-restore --logger 'trx;LogFileName=verification.trx' --results-directory <temp-dir>` | Passed 57, failed 0, skipped 0 on an isolated Docker PostgreSQL 17 fixture. Builds in Release. The existing browser analyzer warning `AV0014` can appear on a clean rebuild. |
| `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` | Passed. |
| `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore` | No known vulnerabilities reported by the available NuGet feed. |
| `dotnet tool run dotnet-ef -- migrations has-pending-model-changes --project src/FanVerse.Infrastructure --startup-project src/FanVerse.Api --context ApplicationDbContext --configuration Release --no-build` | No pending changes. EF CLI 10.0.14 reports a version warning against runtime 10.0.15. |
| `dotnet tool run dotnet-ef -- migrations script <from> <to> --project src/FanVerse.Infrastructure --startup-project src/FanVerse.Api --context ApplicationDbContext --configuration Release --no-build --output <temp-sql>` | Generated baseline, mobile upgrade, full clean install and Down scripts. Each was exercised with `psql -X -q -v ON_ERROR_STOP=1` inside an isolated Docker PostgreSQL 17 fixture. Both fixtures were removed after verification. |
| `git -c core.safecrlf=false diff --check` and `git -c core.safecrlf=false diff --cached --check` | Passed. |
| `uv tool run --from openapi-spec-validator openapi-spec-validator docs/api/auth-v1.openapi.yaml` | Passed. The validator runs as a separate tool. |

The implementation uses the current mobile bearer and a fresh password on the same logout-all request. Both are verified before the stamp update and cross-channel revocation commit. This provides fresh authentication without introducing a separate proof credential. Authenticated password change, permanent account disabling, privileged mobile MFA and tenant RBAC are outside this release slice.

**Release status** Backend work is verified locally. Production issuance defaults to disabled. The staging and device checks require a deployment, real mail access and a runnable signed Flutter build. [Staging runbook](../../docs/setup/AUTH_STAGING.md#mobile-staging-and-production-gate) · [Mobile handoff](login-profile-handoff.md)

## Implementation map

| Area | Files |
| --- | --- |
| Credentials and session contracts | [MobileSessionCredentials.cs](../../src/FanVerse.Application/Features/Authentication/Mobile/Sessions/MobileSessionCredentials.cs) · [IMobileSessionStore.cs](../../src/FanVerse.Application/Features/Authentication/Mobile/Sessions/IMobileSessionStore.cs) |
| Persistence and account security | [MobileSessionStore.cs](../../src/FanVerse.Infrastructure/Features/Authentication/Mobile/Sessions/MobileSessionStore.cs) · [AccountSessionStore.cs](../../src/FanVerse.Infrastructure/Features/Authentication/AccountSessions/AccountSessionStore.cs) · [AddMobileSessions migration](../../src/FanVerse.Infrastructure/Persistence/Migrations/20261126181353_AddMobileSessions.cs) |
| Issuance, validation and logout | [MobileSessionController.cs](../../src/FanVerse.Api/Features/Authentication/Mobile/Sessions/MobileSessionController.cs) · [MobileAccountSessionController.cs](../../src/FanVerse.Api/Features/Authentication/Mobile/Sessions/MobileAccountSessionController.cs) · [MobileSessionAuthentication.cs](../../src/FanVerse.Api/Features/Authentication/Mobile/Sessions/MobileSessionAuthentication.cs) · [MeController.cs](../../src/FanVerse.Api/Features/Profiles/MeController.cs) |
| Mobile email flows | [MobileAccountController.cs](../../src/FanVerse.Api/Features/Authentication/Mobile/Accounts/MobileAccountController.cs) · [Read-only link fallback](../../src/FanVerse.Api/Features/Authentication/Mobile/Accounts/MobileAccountLinkController.cs) |
| Verification and public contract | [MobileSessionTests.cs](../../tests/FanVerse.IntegrationTests/Features/Authentication/Mobile/Sessions/MobileSessionTests.cs) · [PasswordRecoveryTests.cs](../../tests/FanVerse.IntegrationTests/Features/Authentication/PasswordRecovery/PasswordRecoveryTests.cs) · [OpenAPI](../../docs/api/auth-v1.openapi.yaml) |

Suggested commit subject `feat(auth): add native Flutter sessions and account flows`.
