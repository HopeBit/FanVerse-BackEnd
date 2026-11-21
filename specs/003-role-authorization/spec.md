# Sprint 01 role and organization authorization

**Status** The backend developer approved defining role identifiers in this slice. [FanVerseRoles.cs](../../src/FanVerse.Application/Authorization/FanVerseRoles.cs) defines stable names for later policy and membership use. Role assignment and enforcement for organization resources follow the [RBAC sprint task](https://app.clickup.com/t/z8rcteumrr) and [DEC-04](../../docs/architecture/DECISIONS.md#open-decisions-that-block-production-claims). The proposed permissions below come from the FanVerse SRS personas table and `FR-IAM-03`, `NFR-04`, `SEC-01` through `SEC-03`, and `SEC-09`. [Traceability index](../../docs/requirements/TRACEABILITY.md)

| Actor | Role identifier | Allowed operations | Resource boundary |
| --- | --- | --- | --- |
| Guest | Anonymous access | Read published catalog data when routes exist | Public resources only. Profile reads and writes require a valid Bearer credential. |
| Signed-in account | Authenticated account | Read and update its own profile | Implemented. The validated subject selects the account. Profile updates accept only display name and locale. |
| Fan | `Fan` | Use fan features when the corresponding routes exist | Own private data. Shared public resources follow their publication rules. |
| Volunteer | `Volunteer` | Apply for a shift and read own assignments | Own applications and assignments. |
| Organizer Editor | `OrganizerEditor` | Create and edit event drafts | An active editor membership in the event's organization. |
| Organizer Manager | `OrganizerManager` | Publish events, review volunteers, and view organizer aggregates | An active manager membership in the resource's organization. |
| Sponsor Manager | `SponsorManager` | Manage campaigns and view sponsor aggregates | An active manager membership in the campaign's sponsor organization. |
| Platform Admin | `PlatformAdmin` | Perform specifically granted platform governance, audit, and moderation operations | The granted platform permission. Access to sensitive personal or payment data requires its own documented authority. |

## Implementation and acceptance

- Both profile actions derive identity from the validated subject. The profile contract has no caller-supplied account or organization selector. The [profile verification](../002-user-profile/verification.md) confirms that changes by one account leave a second account unchanged.
- Treat the role identifiers as names for future provisioning and checks. For tenant-resource routes, define the operation and required role per endpoint. Resolve the resource's owning organization and verify current membership and permission server-side. Each organization's membership applies to its own resources.
- Before implementing tenant policies, review the role assignment and invitation process, multiple memberships, removal, the source of organization identifiers, and the rule for `403` versus concealed `404` responses. Verify the chosen policy using two organizations, wrong roles, forged organization IDs, revoked memberships, and callers without credentials.
- Verify privileged token revocation with the deferred authentication work before introducing a privileged production route. The current token validation contract must be reviewed against `SEC-09`. The protected product operations in this slice are `GET /v1/me` and `PATCH /v1/me`.
