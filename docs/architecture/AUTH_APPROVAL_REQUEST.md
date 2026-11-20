# Request Tech Lead confirmation — ADR-002 (not yet approved)

**Status: REQUEST TEMPLATE, NOT APPROVAL.** This document and the prior chat discussion do not establish an approved policy. Do not paste a fabricated approval link into `DECISIONS.md`.

Post this text in the team's ClickUp authentication task or an approved PR discussion and request an explicit response from the Tech Lead:

> For FanVerse Sprint 01, can you confirm the temporary plan to validate **standards-based development JWTs** solely for testing guest/public routes and protected API responses? We will not implement a custom production issuer, refresh/session product, or claim OIDC compliance. Production sign-in remains dependent on selecting an OIDC provider. Internal FanVerse user IDs remain distinct from external issuer+subject. Please confirm scope, expiry/revisit date, and any restrictions (test environments only, claims, signing key handling), or propose changes.

Once answered:
1. Record the exact ClickUp or PR permalink and identity of the human approver in ADR-002 under `DECISIONS.md`.
2. State what was and wasn't approved and the date/review milestone.
3. For any implementation, create a task-specific high-risk spec and plan and link them to the approval; review acceptance and negative tests before modifying runtime auth.
4. A confirmation of a development-only exception is **not** approval of a production OIDC provider or design.
