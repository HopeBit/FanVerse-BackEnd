# CI quality and security checks

## What the workflow actually gates
- Build, tests and whitespace checks run on the .NET 10 solution. The GitHub-hosted runner starts a disposable PostgreSQL 17 service for HTTPS integration tests. The test step injects `FANVERSE_AUTH_TEST_CONNECTION` for that job only. The subsequent TRX check fails if no tests ran or any were skipped. A successful job uploads the OpenAPI contract, API guide and TRX report in the `backend-api-v1` artifact. [GitHub Actions PostgreSQL services](https://docs.github.com/en/actions/tutorials/use-containerized-services/create-postgresql-service-containers)
- `dotnet tool restore` plus `dotnet tool run dotnet-ef -- --version` check the **project-local** `dotnet-ef 10.0.14` manifest on a runner. Hosted CI execution remains unverified; local results belong in the dated baseline or task evidence.
- `dotnet package list ... --vulnerable --include-transitive --no-restore` is a **report**, not a guaranteed failure condition when a vulnerability exists.
- The actual dependency gate is `dotnet restore` with root `Directory.Build.props` (`NuGetAudit=true`, `NuGetAuditMode=all`, `NuGetAuditLevel=low` and `WarningsAsErrors` for `NU1903` high, `NU1904` critical). `NU1900` **also blocks in GitHub CI** (the `CI=true` environment) if the vulnerability feed cannot be reached. On a developer machine it remains a warning to accommodate limited/offline connectivity; do not call a failed audit clean.
- Trivy secret scan checks the **checked-out filesystem**, not all Git history. Exit code 1 on findings. Third-party action is pinned to the **full Git commit SHA** `ed142fd0673e97e23eac54620cfb913e5ce36c25` (verified against GitHub's official signed `v0.36.0` release tag). Both official `checkout` and `setup-dotnet` actions are also pinned to current verified commit SHAs. A commit SHA fixes the action source; transitive downloads, scanner databases, and package feeds still need supply-chain oversight.

## March 2026 Trivy supply-chain incident
Official advisory: https://github.com/aquasecurity/trivy/security/advisories/GHSA-69fq-xp46-6x23
- Affected March 19 tag hijacking; pinned v0.36.0 was **released April 22, 2026** (after the incident). It is inaccurate to assert this version itself was compromised by the March incident.
- We pin the immutable commit ID nonetheless because movable tags can be hijacked. Consider GitHub secret scanning and push protection in repository settings if the organization plan/permissions allow; these are complementary protections, not automatic features of this ZIP.
- Verify action dependencies and binaries on future updates. Do not use `@latest` for scanner action or binary versions.

## How to test the NuGet warning gate
1. In the actual checked-out project run `dotnet tool restore`, `dotnet tool run dotnet-ef -- --version`, then `dotnet restore FanVerse.slnx`.
2. To **prove the warning-as-error behavior**, create a separate disposable fixture in a throwaway workspace, referencing a well-documented vulnerable package version solely for the test (do not add it to FanVerse). Apply the same `Directory.Build.props` and restore against a reachable vulnerability feed. Expect non-zero exit and `NU1903`/`NU1904`. Remove the throwaway fixture afterwards. Do not introduce known-vulnerable dependencies into the application repository or bypass the gate in CI.
3. A working vulnerability source is required; passing restores cannot prove an empty advisory database is accurate. CI and local .NET tests have **not** been executed in the developer's checkout by this kit generator.

## Not covered yet
The PostgreSQL tests use isolated databases created from the current EF model. Migration rollout validation, delivery through the staging SMTP provider, and deployed mobile callbacks require separate evidence. Docker image vulnerability scanning, SBOM, Git history scanning, branch protections, SAST and production release certification are outside these checks.

## Environment setup
- The optional `scripts/codex-cloud-setup.sh` restores tools and the solution, but has **not** been executed in a Codex Cloud environment. It never runs migrations or requires `.env`.
- On Windows run `scripts/verify.ps1`; under bash use `bash scripts/verify.sh` even when executable permissions were dropped by extraction.
