# Working with Codex on FanVerse

## GitHub integration workflow

The GitHub repository's default branch is `develop`. As verified on 20 December 2026, both `develop` and `main` have a pull-request requirement, non-fast-forward restrictions and deletion protection. Start a scoped local feature branch from the current `develop`, prepare coherent Conventional Commits, and run the relevant verification. Submit a PR into `develop` when the developer authorizes publication. Follow the team's release process for promotion to `main`. The CI workflow validates pull requests and pushes to both long-lived branches. Verify the live branch rules before publication; keep deployment secrets outside the repository.

## Route tasks by risk, not bureaucracy
**Lightweight (docs, tests-only, formatting, small bug with no auth/API/DB effect):** inspect current files and relevant references; document the expected change and acceptance test in the task or PR description; implement, run focused checks and review. A separate spec folder is optional.

**Standard feature/behavioral change:** locate SRS IDs in `TRACEABILITY.md`, inspect matching clauses, read relevant ADRs; create/use `specs/<id>-<slug>/spec.md` with testable acceptance, a concise `plan.md` and verification evidence. Do not read 71 KB of SRS every time.

**High-risk (auth/authz, tenant access, migrations, privacy, external integrations, payments/rewards):** inspected source → written spec and threat/negative tests → **human approval with reviewer/reference recorded** → reviewed plan + rollback/data impact → tasks → implementation and tests → independent diff review. **In an autonomous/Codex Cloud run, if human-approved spec/plan evidence is absent, only prepare proposal documents and STOP. Do not implement high-risk code, apply migrations, or presume approval.**

Any agent report must separate verified observations from assumptions, actual test results from NOT RUN, and user instructions from source obligations. Do not commit/push/deploy without explicit instruction. The separate DbMigrator was deferred in the 19–20 Nov 2026 baseline; consult `BASELINE.md` for updated status.

## Search instead of loading whole SRS
```sh
rg -n 'FR-IAM-03|SEC-01|NFR-04' docs/requirements/TRACEABILITY.md docs/requirements/FanVerse_SRS_extracted.txt
```
Use the original `FanVerse_SRS.pdf` for exact normative wording and the version discrepancy. See `docs/requirements/SRS_REFERENCE.md`.

## Refresh stale baseline before implementation
The baseline is a dated observation, not live state. Run `git status --short`, `git log -1 --oneline`, `dotnet sln FanVerse.slnx list`, and relevant tests on the branch you actually opened. Check whether `InitialIdentity` is present, not whether it was applied, and don't apply it as part of inspection. Record discrepancies before coding.

## Copy/paste: analyze a task, no edits
```
Inspect the current FanVerse repository and git diff. Read AGENTS.md.
Task: <one coherent work unit>. Relevant requirement IDs: <FR/NFR/SEC>.
Read only matching SRS sections, relevant ADRs and nearby code/tests.
Do NOT edit code yet. Report: verified status with file references;
proposed acceptance criteria; risks/ambiguous decisions; selected workflow
(light/standard/high-risk); tests including negative/security cases;
small implementation plan and rollback/data implications if any.
Do not implement deferred work unless this task explicitly includes it.
```

## Copy/paste: implement after approved scope
```
Implement the agreed task from the scoped spec/PR acceptance criteria.
Follow AGENTS.md and docs/conventions/CODE.md. Include relevant tests,
OpenAPI, config and migration changes; no unrelated refactors. Run
applicable verification and report exact results, unrun checks, and risks.
Do NOT auto-commit, push, deploy, or apply migrations.
```

## Copy/paste: independent review
```
Review the current diff against the agreed scope, matching SRS IDs,
relevant ADRs, and tests. Findings first with severity, file/line,
reproduction, and suggested fix; specifically check auth/tenant/PII,
API compatibility, concurrency/idempotency and schema/data risks.
Do not edit files in this review pass.
```

## Local / cloud and review gates
The same `AGENTS.md` and specs work in local Codex and on an authorized cloud Git checkout. Cloud may lack Docker, private NuGet access, and uncommitted files. CI is configured for restore/build/test/format/audit/secrets without local PostgreSQL, but a hosted run is not yet verified. True database integration needs a later isolated PostgreSQL test setup; the current model/migration metadata test does not establish that.

**Commit size:** after a coherent verified unit similar to founding the solution/projects, review staged changes and request approval. Do not commit each line or lump the whole sprint.
