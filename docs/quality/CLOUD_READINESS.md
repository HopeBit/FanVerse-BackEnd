# Cloud-compatible development and future production readiness

## Portable project guidance
- Repository-owned `AGENTS.md`, feature specs, code conventions, ADRs and CI travel with any agent using an authorized checkout. This does not require a particular paid model.
- Use `global.json` for .NET 10 SDK selection, `.config/dotnet-tools.json` for local EF CLI, and scripts for repeatable verification. Cloud environments must be provisioned with a compatible SDK and network access to NuGet where allowed.
- Do not require Windows-only paths, Docker Desktop, or a developer `.env` to run basic builds/tests. Database tests need an isolated CI Postgres service or a Docker-capable environment; report missing infrastructure rather than fabricating results.
- **Repository path:** local `origin` points to `github.com/HopeBit/FanVerse-BackEnd.git` as inspected on 20 November 2026. The local branch reports `origin/main: gone`; remote state and agent GitHub App authorization have not been verified.
- Codex Cloud may not have local uncommitted files. Only code pushed to a branch reachable by its GitHub integration is available there.

## Optional actual Codex Cloud setup
See `docs/setup/CODEX_CLOUD.md` for the setup command `bash scripts/codex-cloud-setup.sh`, network requirements, SDK restore, and separate-agent-shell PATH handling. The script has not been executed on a real Codex environment. This is *development environment setup*, not production hosting.

## Connect Codex Cloud when approved
1. Ask a HopeBit organization owner to approve the Codex GitHub App's repository access, as necessary. Verify access; do not treat an external 404 as proof the repo does not exist.
2. Review and push the repository changes to an approved development branch; never upload `.env`, real credentials, secrets, or unapproved docs.
3. Configure the cloud environment to use .NET 10 and run restore/build/tests. A cloud task does not automatically inherit local Docker, Postgres volumes, or personal network access.
4. Keep Codex permissions minimum necessary. Do not provide production credentials. Require reviewed PRs and branch protections.

## Separate future production gate — not achieved
Production still requires: approved OIDC provider and authorization model, isolated and encrypted DB access, tested schema rollout/rollback, secret manager, pinned/scanned images, TLS, logs/metrics/traces, health checks, backup/restore drill, incident plan, privacy/retention assessment, supported scaling/capacity evidence, staging verification and explicit go/no-go. CI build and secret scan are useful checks, **not** production certification.
