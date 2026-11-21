# Current-user profile verification

Release `dotnet test FanVerse.slnx --configuration Release --artifacts-path $fanVerseBuildPath` passed 20 tests with zero failures or skips. The profile integration test used HTTPS, OpenIddict Bearer validation, and a disposable PostgreSQL 17 database. Set `FANVERSE_AUTH_TEST_CONNECTION` to an isolated server to reproduce it. The fixture creates a unique database from the current EF model. Provision the disposable server separately from local development or production.

| Case | Request or setup | Expected evidence |
| --- | --- | --- |
| Unset profile | GET with a valid access token for a fixture account | `200` with the existing `userId` and `null` profile fields. |
| Partial update | PATCH `{"displayName":"  Fan One  "}`, then GET | Both responses contain `Fan One`; locale stays as previously stored. |
| Locale persistence | PATCH the locale, issue a fresh access token for the same account, then GET | The locale remains stored across tokens. |
| Input boundaries | Submit blank, overlength, null, embedded null character, unsupported locale, empty object, and non-string values | `400` with validation details and preserved stored values. |
| Atomic validation | Submit a valid display name together with an unsupported locale | `400` and both saved fields keep their prior values. |
| Authentication | Send requests without credentials, with an expired credential, and with a valid token for an absent account | Both actions return `401`. |
| Ownership | PATCH as A, then GET as B. Send an attempt to set B's `userId`, or to edit `roles` or `email` | B's profile stays unchanged. Unexpected properties return `400`. |
| Concurrent updates | Hold both requests before the database update, then let them set different fields | Both return `200` and the next read contains both changes. |
| OpenAPI and versioning | Read `/openapi/v1.json` and request `/v2/me` | Documented GET and PATCH require Bearer security, PATCH allows only the editable fields, and the unsupported route returns `404`. |

Generated and reviewed the forward and rollback SQL with `dotnet ef migrations script MakeNormalizedEmailUnique AddUserProfile` and `dotnet ef migrations script AddUserProfile MakeNormalizedEmailUnique`, using Infrastructure as the project and API as the startup project in the `MigrationDesign` environment. The forward script adds nullable `DisplayName` and `Locale` on `AspNetUsers`. Reversing it drops both columns and their stored values. `dotnet ef migrations has-pending-model-changes` reported that the model matches the migration snapshot.

The profile test created its disposable schema from the EF model. Applying the source migration to an existing development or production database is pending.
