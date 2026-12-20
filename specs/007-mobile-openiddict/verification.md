# Unified OpenIddict mobile verification

## Phase 0 — Specification and decision record

**Date** 2026-12-20. **State** Documentation prepared and implementation authorized. Source inspection used the local checkout at `561928b` with existing uncommitted work. No application runtime, database or client registration has been changed by this phase.

| Check | Result / evidence |
| --- | --- |
| Tech Lead architecture direction captured | Recorded in the [approval record](spec.md#approval-record) and [ADR-007](../../docs/architecture/DECISIONS.md#adr-007--unified-openiddict-issuance-for-flutter). |
| Requirements and prior decision reconciled | Replacement FR-IAM-01 wording and DEC-04 exception in [specification](spec.md#dec-04-and-fr-iam-01-amendment), linked from SRS reference and traceability. Historical PDF and previous accepted amendment retained. |
| Contract and feature boundaries documented | Proposed native public client, grant, scope, identity, lifetime, eligibility, denial, provisioning and migration behavior in [specification](spec.md). Production web client IDs/callbacks and deployment values require operator input before activation. |
| Independent acceptance inventory and test mapping | [Acceptance cases](acceptance-cases.txt) and [test mapping](test-mapping.md). Every planned case needs evidence for the new path. Existing test methods were inspected, not executed for this phase. |
| Documentation consistency | PASS. A PowerShell `Select-String`/range-expansion check found 72 unique case IDs, 72 mapped IDs, zero missing or unexpected IDs, zero duplicate IDs or mappings, zero trailing-whitespace lines in the five feature documents, and zero missing relative link targets across the nine edited documents. `git diff --check -- docs/architecture/DECISIONS.md docs/requirements/SRS_REFERENCE.md docs/requirements/TRACEABILITY.md` reported no whitespace errors (Git emitted line-ending notices). |
| Runtime implementation approval | Backend developer authorized implementation and commits after receiving the specification and checklist. [Approval record](spec.md#acceptance-and-approval-record). |
| GitHub integration workflow | GitHub repository metadata identifies `develop` as the default branch. Both `develop` and `main` point to `561928b7e7ae3ea19026cc57919dde08a8842f6b` and are protected by ruleset 29014813 (pull request required, branch deletion and non-fast-forward restrictions). Implement on `feature/unified-mobile-auth`, target `develop` in a future PR. CI runs on pull requests and pushes to main. |

## Remaining phases

| Phase | Status | Exit evidence |
| --- | --- | --- |
| 1 — shared issuer foundation | NOT RUN | Client registration, shared principal, staff-web policy, real browser regressions |
| 2 — initial grant | NOT RUN | Mobile grant HTTP integration, account eligibility, concurrency, throttling |
| 3 — lifecycle | NOT RUN | Rotation, replay, revoke, logout-all, reset, independent devices |
| 4 — security/performance | NOT RUN | Security review, quality gates, measured workload and operational limits |
| 5 — Flutter integration | NOT RUN | Verified API contract, actual Flutter/web client acceptance |
| 6 — cutover | NOT RUN | Legacy retirement, rollback rehearsal, final regression and release authorization |

Record commands, outcomes, counts and case IDs after each phase. Build, automated tests, vulnerability audit, staging, device checks and deployment were not executed in Phase 0. Previous verification results in other specs are historical and do not establish the new endpoint's behavior.
