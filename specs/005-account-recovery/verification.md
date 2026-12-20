# Account recovery verification

**Result** The Release suite passed 40 tests with zero failures or skips on an isolated PostgreSQL 17 container. The test host used HTTPS, a temporary encrypted Data Protection key ring and a capturing email transport. [Approved specification](spec.md) · [Test implementation](../../tests/FanVerse.IntegrationTests/Features/Authentication/PasswordRecovery/PasswordRecoveryTests.cs)

| Coverage | Evidence |
| --- | --- |
| Recovery flow | A valid email link could be opened repeatedly before submission, and concurrent submissions committed one reset. Sign-in accepted the new password and rejected the old one. An email notification was queued after commit. |
| Proof isolation | Expired or altered proofs, a mismatched account, registration proof, missing antiforgery and a weak password were rejected. An existing access token stayed active after rejected requests. |
| Session invalidation | A completed reset made the target's access-only grant, refresh grant and outstanding authorization code unusable. The old browser cookie was cleared on the next authorization request. A second account kept access and could refresh. |
| Races and rollback | A paused authorization from the old browser session could not create a new grant after recovery. A paused refresh could not yield usable successor tokens. An injected authorization write failure rolled back the password change and allowed a retry. |
| Privacy and rate limits | An intentionally blocked mail sender did not block the browser confirmation. Unknown and unconfirmed addresses received the same browser response. Injected delivery failure allowed a retry. Normalized-address suppression, per-IP limits, and the `429` response were exercised. |

## Commands and remaining checks

| Command | Result |
| --- | --- |
| `dotnet build FanVerse.slnx --configuration Release --no-restore` | Passed with the existing `AV0014` warning for the browser authorization controller. |
| `dotnet test FanVerse.slnx --configuration Release --no-build --logger 'trx;LogFileName=recovery.trx' --results-directory <temp-results>` | Passed 40, failed 0, skipped 0. Set `FANVERSE_AUTH_TEST_CONNECTION` to a disposable PostgreSQL 17 server to reproduce. |
| `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` | Passed. |
| `git diff --check` | Passed. |
| `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore` | A retry after a DNS failure reached NuGet. The available feed reported no known vulnerable packages. |

The OpenAPI 3.1 document passed schema validation, and local documentation links resolved. Hosted CI on this change, real SMTP delivery and deployment across multiple replicas were **NOT RUN**. Enabling recovery requires the issuer, mail and key settings in the [staging runbook](../../docs/setup/AUTH_STAGING.md#account-recovery).
