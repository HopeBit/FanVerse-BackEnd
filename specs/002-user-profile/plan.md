# Current-user profile implementation plan

**Status** Reviewed for implementation by the FanVerse backend developer in the conversation confirming the [profile specification](spec.md).

1. Keep the existing `userId` response property, Bearer authentication, and API versioning. Derive the account ID from the validated token subject.
2. Store the editable fields on the existing Identity account using nullable columns so existing users can set preferences later. Review the EF source migration for additive schema changes. Reversing the migration removes saved preferences in both columns. Applying schema changes to a working database is a separate authorized operation.
3. Keep DTOs in API, validation in Application, and persistence in Infrastructure. Validate the complete patch before changing the account. Update the submitted values with a single PostgreSQL row update. Preserve other values and rotate Identity's concurrency stamp so concurrent tracked Identity writes detect the update. Read the response in the same transaction.
4. Verify the [acceptance cases](verification.md) against isolated PostgreSQL. Update OpenAPI and the [Sprint 01 API reference](../../docs/api/sprint-01.md) with the implemented contract and test results.

After completing the profile foundation, plan and implement public account sign-up.
