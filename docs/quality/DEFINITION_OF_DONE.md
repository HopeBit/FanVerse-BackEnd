# Definition of Ready and Done — proportional to risk

## Ready
- Scope, expected behavior, and test/acceptance checks are written somewhere reviewable: task/PR for low-risk, feature spec for behavior changes, approved spec+plan for high-risk.
- Relevant SRS IDs, ADRs and API/data/auth boundaries considered as needed; conflicts/approvals recorded rather than guessed.
- Security/tenant/migration changes include negative tests, data classification and rollback impact in plan.

## Done for a coherent work unit
- Implemented only agreed behavior and updated affected docs/contracts/traceability.
- Relevant happy/invalid/unauthorized/wrong-tenant tests written and executed where applicable; no false claims from template tests.
- Build/tests/format, dependency audit, secret scanning and review evidence recorded; omitted/unavailable checks explicitly marked NOT RUN.
- No tracked secrets or PII; migration and rollback reviewed when schema is touched. The Development auto-migration path observed in local uncommitted work is a known open decision (ADR-003), not an approved production deployment pattern.
- Diff reviewed; risks and unapproved requirements stated; no automatic commits, pushes, releases or environment mutations.

## Separate production release gate (currently NOT met)
Approved OIDC/tenant policy, tested real DB integration, isolated environments/secrets, TLS, telemetry, deployment controls and migration rollback, approved privacy/retention, backups+restore drill, performance targets, operations/on-call, and explicit go/no-go are mandatory before claiming production readiness.
