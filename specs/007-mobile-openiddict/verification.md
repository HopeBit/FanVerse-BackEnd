# Unified OpenIddict mobile verification

## Phase 0 — Specification and decision record

**Date** 2026-12-20. **State** Documentation prepared and implementation authorized. Source inspection used the local checkout at `561928b` with existing uncommitted work. No application runtime, database or client registration has been changed by this phase.

| Check | Result / evidence |
| --- | --- |
| Tech Lead architecture direction captured | Recorded in the [approval record](spec.md#acceptance-and-approval-record) and [ADR-007](../../docs/architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter). |
| Requirements and prior decision reconciled | Replacement FR-IAM-01 wording and DEC-04 exception in [specification](spec.md#dec-04-and-fr-iam-01-amendment), linked from SRS reference and traceability. Historical PDF and previous accepted amendment retained. |
| Contract and feature boundaries documented | Proposed native public client, grant, scope, identity, lifetime, eligibility, denial, provisioning and migration behavior in [specification](spec.md). Production web client IDs/callbacks and deployment values require operator input before activation. |
| Independent acceptance inventory and test mapping | [Acceptance cases](acceptance-cases.txt) and [test mapping](test-mapping.md). Every planned case needs evidence for the new path. Existing test methods were inspected, not executed for this phase. |
| Documentation consistency | PASS. A PowerShell `Select-String`/range-expansion check found 72 unique case IDs, 72 mapped IDs, zero missing or unexpected IDs, zero duplicate IDs or mappings, zero trailing-whitespace lines in the five feature documents, and zero missing relative link targets across the nine edited documents. `git diff --check -- docs/architecture/DECISIONS.md docs/requirements/SRS_REFERENCE.md docs/requirements/TRACEABILITY.md` reported no whitespace errors (Git emitted line-ending notices). |
| Runtime implementation approval | Backend developer authorized implementation and commits after receiving the specification and checklist. [Approval record](spec.md#acceptance-and-approval-record). |
| GitHub integration workflow | GitHub repository metadata identifies `develop` as the default branch and repository visibility as public. Both `develop` and `main` point to `561928b7e7ae3ea19026cc57919dde08a8842f6b` and are protected by ruleset 29014813 (pull request required, branch deletion and non-fast-forward restrictions). Implement on `feature/unified-mobile-auth`, target `develop` in a future PR. This branch's CI configuration also runs on pushes to `develop`. No push, remote branch creation, PR or merge was performed. |

## Local implementation and verification

| Phase | Status | Exit evidence |
| --- | --- | --- |
| 1 — shared issuer foundation | Implemented; local regression passed | Explicit mobile-client provisioning and scoped permissions, shared principal, default-off switch, staff-web allowlist and real browser/profile authorization regression. |
| 2 — initial grant | Implemented; core integration passed | Credential and eligibility validation, account/IP/global process-local budgets, Identity lockout, generic denial, request bounds, independent authorizations and reset-before-authorization race. Remaining exhaustive cases are identified in the plan. |
| 3 — lifecycle | Implemented; core integration passed | Rotation, replay, wrong-client isolation, simultaneous refresh and revoke, logout-all with mobile bearer, legacy coexistence and password reset. Shared lifecycle regressions remain in the suite. |
| 4 — security/performance | Local verification; release checks pending | HTTPS rejection, safe log events, rate limits and concurrent sign-in. Dependency audit patched. Multi-replica abuse/load, key and proxy configuration, actual client logging and operational security checks remain pending. |
| 5 — Flutter integration | Backend contract prepared and validated | OpenAPI, API guide and runbook updated. Physical Android/iOS and deployed web callback/CORS acceptance NOT RUN. |
| 6 — cutover | Transition controls ready; activation NOT RUN | New issuance defaults off; independent legacy switches permit controlled retirement and compatible rollback. No production account, client registration, data migration, issuer activation or legacy table deletion was performed. |

### Executed checks

| Command/check | Actual outcome |
| --- | --- |
| `dotnet test FanVerse.slnx --configuration Release --no-build --logger 'console;verbosity=minimal'` with `FANVERSE_AUTH_TEST_CONNECTION` pointing at isolated PostgreSQL 17 | Baseline before mobile grant changes: 96 passed, zero failed or skipped. Existing local code and approved design saved in baseline feature-branch commit `6112c61`. |
| `dotnet test FanVerse.slnx --configuration Release --no-restore --filter 'FullyQualifiedName~MobileLoginGrantTests' --logger 'console;verbosity=minimal'` | Initial custom-grant coverage: 7 passed, zero failed or skipped after fixing the fixture's configuration ordering. |
| Complete new-path and regression suite (`dotnet test FanVerse.slnx --configuration Release --no-restore --logger 'console;verbosity=minimal' --logger 'trx;LogFileName=mobile-openiddict-patched.trx' --results-directory 'artifacts/mobile-openiddict-tests'`) | Final run with patched packages and web/mobile identity comparison, **111 passed, 0 failed, 0 skipped**, including 15 new custom-grant tests. Test duration 2m 50s. Earlier complete runs passed 109 and 111 tests after resolving test-only infrastructure issues. TRX reports are under ignored `artifacts/mobile-openiddict-tests/`. Tested runtime commits: `8bd55a2` and `bf46d9c`. |
| `dotnet restore FanVerse.slnx` | Passed with security dependency updates to `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and `Microsoft.Bcl.Cryptography` 10.0.16. The installed ASP.NET Core and .NET runtimes are 10.0.16. |
| `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore` | Initial run identified CVE-2026-136581, CVE-2026-128145 and CVE-2026-133289. After update all five projects reported no known vulnerable packages from the configured NuGet source. See [Identity advisory](https://github.com/advisories/GHSA-47j5-f64q-w7xc), [cryptography advisory](https://github.com/advisories/GHSA-jhxf-6qff-p2jg) and [ASP.NET Core advisory](https://github.com/advisories/GHSA-fq9x-gv3c-8fxr). |
| `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` | Passed after correcting new test whitespace. |
| `uv run --offline --no-project --with openapi-spec-validator python -m openapi_spec_validator docs/api/auth-v1.openapi.yaml` | Passed, OpenAPI 3.1 contract OK. |
| `git diff --cached --check` | No whitespace errors on the staged runtime change. Git emitted line-ending notices. |

The test environment was a dedicated disposable PostgreSQL 17 container bound to loopback on a random port, with a unique database per fixture. Initial full runs exposed timeouts during per-host database deletion and connection exhaustion from pooled connections across unique test databases. The test fixture now disposes hosts without deleting active per-host databases, disables pooling for these disposable test connections, and leaves database cleanup to the disposable container. Application production connection pooling remains unchanged. The current pre-existing AV0014 warning on the browser authorization controller is unrelated to the mobile protocol implementation.

### Acceptance evidence and remaining risk

`MobileLoginGrantTests` verifies the custom protocol and scoped client registration (C01, C03, C05–C09, C12–C13), eligibility/lockout/rate behavior (A01–A04, A06, A11–A12), authenticated profile and role transitions (P01, P05, P07), refresh/replay, concurrent redemption and wrong-client denial (R01, R04–R07), session revocation and account-wide logout/reset (L01, L03–L04, L06–L07, L10), and cleartext HTTP rejection (O01). `OrganizationAuthorizationTests` verifies both actual issuances return the same profile and a mobile grant for a staff organization member cannot use staff-web routes; browser sign-in, refresh/logout, recovery, and profile suites supply complementary regression coverage. Some IDs cover multiple assertions, so this is evidence of exercised behaviors rather than a claim that every variant in all 72 cases passed. The existing browser security-stamp and expiry cases exercise shared handlers; additional mobile-specific malformed, expiration, fault-injection and timing-distribution cases remain in `acceptance-cases.txt`.

The core backend code has been reviewed for subject/client binding, stamp and authorization consistency, scope restriction, raw credential exposure, rate limit ordering, and transition compatibility. Residual risks requiring release evidence are public-app impersonation and direct credential exposure under the approved DEC-04 exception, distributed rate limits when deploying multiple replicas, load limits at the agreed workload, actual HTTPS/certificate and trusted-proxy configuration, ingress and device log redaction, approved web client/callback IDs, and Flutter storage/deep link/refresh behavior. The twelve-account concurrent test is a functional concurrency check. It does not establish production capacity for 10,000 simultaneous users. Apply a refreshed runtime/container base at least 10.0.16 and validate the published image in CI before production activation.

The full 72-case inventory is retained as the acceptance reference. A later reviewed rollout must use the actual final revision and close the outstanding cases. No deployment, staging or physical-device acceptance is claimed.
