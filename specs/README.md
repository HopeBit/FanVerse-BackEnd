# Feature specifications — proportional workflow

**Low-risk** typo/docs/format/simple non-behavior change: task or PR description with acceptance and verification is enough.

**Behavior-changing** feature: use a folder such as `specs/001-profile/` with `spec.md`, `plan.md` (brief), `tasks.md` when useful, and `verification.md` or PR evidence.

**High-risk** identity, authorization/tenant, migrations, privacy, external provider, rewards/payments: write and review full spec+plan including threat/negative cases, data effects and rollback before implementation.

Templates are in `docs/templates/`. Search only relevant requirement IDs in the complete `docs/requirements/TRACEABILITY.md`; confirm exact text in the canonical SRS. **Spec Kit not installed**; see `docs/setup/SPECKIT.md`.
