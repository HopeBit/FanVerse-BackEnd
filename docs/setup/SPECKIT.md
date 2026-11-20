# Spec Kit decision — postponed

**Current decision:** Do **not** install GitHub Spec Kit in this repository yet. The existing `AGENTS.md`, `docs/templates/`, `specs/`, and `docs/workflows/CODEX.md` already provide one lightweight spec-driven workflow; running two competing generators introduces avoidable drift.

If a later team decision adopts Spec Kit, first review how it maps to and replaces current templates, archive/migrate existing specs, protect the dirty working tree, confirm current official CLI/integration commands, and test on a disposable branch. Do not execute `specify init --here --force` automatically.

Useful official sources for a later decision:
- https://github.github.com/spec-kit/
- https://github.github.com/spec-kit/how-to/existing-projects.html
- https://github.github.com/spec-kit/integrations/codex.html
