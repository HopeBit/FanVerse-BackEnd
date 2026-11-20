# Codex Cloud environment — optional setup

This guide is for **Codex running remotely**, not Claude Code and not production hosting. For local Codex on Windows, use `scripts/verify.ps1` and Docker Compose as appropriate. No cloud connection has been validated for the private HopeBit repository.

## Connect only with authorization
1. Ensure the HopeBit organization owner has authorized the Codex GitHub integration for the private repository. Do not infer that an inaccessible repository is nonexistent.
2. Review and commit the intended changes to a branch. **Uncommitted local Docker/Identity work is not part of a cloud checkout.** Never push `.env`, production credentials, test PII or anything you do not have permission to share.
3. In Codex Cloud environment configuration, select the authorized repository/branch. Configure the setup command as:

   `bash scripts/codex-cloud-setup.sh`

4. The script checks for .NET 10; otherwise it installs SDK `10.0.403` via Microsoft's official HTTPS installer, sets shell startup PATH, then restores the pinned local EF tool and solution packages, builds and runs the baseline tests. It does **not** start Docker, set up PostgreSQL, create the DbMigrator or apply migrations.
5. Confirm environment setup output; run `dotnet --version`, `dotnet tool run dotnet-ef -- --version`, `dotnet test FanVerse.slnx` inside a cloud agent task. If `dotnet` is not found in the agent shell, configure `DOTNET_ROOT=$HOME/.dotnet` and prepend `$HOME/.dotnet` to `PATH` in the environment, or use a compatible preinstalled SDK image. Setup-shell exports alone are not persistent.

## Networking and secrets
- Dependency restore requires the Microsoft SDK download host (if .NET 10 is missing) and the configured NuGet sources. Verify your environment's setup network policy; don't use `--ignore-failed-sources` to create false confidence.
- Prefer limited network access and approved dependency registries. The task-phase internet policy is independent of the setup phase; do not open public unrestricted network access casually.
- No production secrets or database credentials are required for the basic setup. Never paste secrets into a script or commit them.
- Integration tests against actual PostgreSQL need a separately reviewed isolated service/database provisioned for tests and explicit cleanup. A green setup without DB is **not** full integration verification.

## Codex ↔ Claude Code compatibility
- Current Claude Code (v2.1.277+) can read root and nested `AGENTS.md` directly when there is no overriding project `CLAUDE.md`/`CLAUDE.local.md`. This is why there is no duplicate `CLAUDE.md` in this kit.
- If your installed Claude Code is older or your workspace already has a `CLAUDE.md`, use a minimal `CLAUDE.md` with one line `@AGENTS.md` to import the same instructions (confirm loading with `/context all`). Do not copy/paste the policies into two files.
- Codex Cloud and Claude Code on the web are different products/environments; each needs its own repository permissions and setup.

References:
- https://learn.chatgpt.com/docs/environments/cloud-environments
- https://learn.chatgpt.com/docs/environments/cloud-environment (legacy; setup-shell persistence guidance)
- https://code.claude.com/docs/en/memory
