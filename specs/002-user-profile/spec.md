# Current-user profile foundation

**Status** Implementation authorized by the FanVerse backend developer in the conversation reviewing this scope. This Sprint 01 slice covers `displayName` and `locale` for the account's own profile. The [profile task](https://app.clickup.com/t/z8rcteumrq) tracks sprint acceptance.

**Requirements** `FR-IAM-02` covers saved preferences. `FR-IAM-04` covers viewing and editing permitted profile fields. `NFR-04` requires server-side access enforcement. See the [traceability index](../../docs/requirements/TRACEABILITY.md).

## API contract

| Request | Expected behavior |
| --- | --- |
| `GET /v1/me` | Return the current user's profile. Keep the existing `userId` and add nullable `displayName` and `locale` fields. |
| `PATCH /v1/me` | Accept a JSON object containing at least one editable field and return the saved profile. Omitted fields keep their current values. Allowed locales are `ar` and `en`. Trim display names and reject blank values or values longer than 100 characters. Supplied values must be strings. |

Both actions use the OpenIddict Bearer validation scheme. The validated `sub` identifies the account for both operations. Use request and response DTOs with an explicit allowlist. Reject unexpected properties such as `userId`, `roles`, or `email` in PATCH with `400`.

## Acceptance checks

- An existing account can read its profile and sees `null` for fields it has yet to set.
- A partial update persists across requests, keeps omitted fields, and returns only the current user's profile fields.
- Missing or invalid credentials return `401`. An invalid locale, invalid display name, or an unexpected property returns `400` and leaves the stored profile intact.
- Updating profile A with A's token leaves profile B intact. Requests containing B's ID are rejected before writing.
- A PATCH with both fields is atomic. If either field is invalid, the full patch is rejected. Concurrent updates to distinct fields preserve both changes. When two updates set the same field, the later database update takes effect.

Preferred team, fan interests, and onboarding role selection remain open under `FR-IAM-02`. Privileged roles and organization membership follow the [authorization proposal](../003-role-authorization/spec.md).

## Sprint 02 profile acceptance

The working fields for [BE-02](https://app.clickup.com/t/z8rctey0xe) are the existing approved `displayName` and `locale`. The backend developer deferred preferred team and fan interests beyond this sprint during the account-recovery discussion. These fields remain open under `FR-IAM-02` and require defined source identifiers and a reviewed profile contract before implementation. Acceptance evidence should include a new access token for the same account, a two-account ownership check, invalid input, and the migration for the stored fields.
