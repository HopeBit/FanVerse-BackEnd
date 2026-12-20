# Flutter authentication integration

**Status** Accepted for implementation. The backend developer reported team acceptance of the SRS amendment and design and authorized the phases to proceed in this conversation. See the [approval record](#approval-record) and [verification checklist](verification.md).

**Successor** The Tech Lead's 20 December 2026 direction selects a shared OpenIddict issuer and a first-party Flutter custom grant. [New specification](../007-mobile-openiddict/spec.md) and [transition plan](../007-mobile-openiddict/plan.md). This document remains the record of the previous native issuer and its account lifecycle behavior until migration.

This scope covers email-first sign-up, sign-in, session renewal, sign-out from the current device and email-based password recovery in the Flutter app. It preserves internal account ownership and the existing `GET/PATCH /v1/me` response contract. Social sign-in, expansion of profile fields, organization permissions and role assignment stay outside this scope. The [mobile screen review](mobile-screens.md) maps the supplied designs to the approved registration and recovery flows and records the remaining product decisions.

## Architecture decision

Flutter renders the email and password forms and calls FanVerse directly over HTTPS. Identity verifies the same existing account used by the web. FanVerse issues opaque credentials backed by a dedicated mobile session and token store. A shared API policy verifies credentials through their respective validators and maps them to the same internal GUID. OpenIddict continues serving the web's Authorization Code + PKCE flow. [ADR-004](../../docs/architecture/DECISIONS.md#adr-004--fanverse-hosted-token-issuance-with-openiddict) · [Proposed ADR-006](architecture-review.md#13-proposed-adr-006--first-party-flutter-session-boundary)

The accepted amendment to `FR-IAM-01` scopes OIDC to web sign-in and defines the first-party Flutter path. `FR-IAM-04` governs profile ownership, `NFR-03` secure transport and secret handling, and `SEC-09` revocation. `NFR-16` applies to release gating. [Requirements](../../docs/requirements/TRACEABILITY.md) · [SRS amendment](../../docs/requirements/FanVerse_SRS_FR-IAM-01_amendment.pdf)

External provider evaluation is deferred. [Provider research for later review](provider-evaluation.md)

The existing OAuth issuer retains its authorization code and refresh endpoints. OAuth's Password Grant and an application-controlled WebView are outside the design. [Native-app OAuth guidance](https://www.rfc-editor.org/rfc/rfc8252.html#section-6) · [OAuth security BCP](https://www.rfc-editor.org/rfc/rfc9700.html#section-2.4)

## Acceptance criteria

| Scenario | Expected behavior in the selected design |
| --- | --- |
| Sign-in and profile | An eligible account signs in and reads or edits its own profile. The same account keeps its `userId` on Flutter and web. Unknown accounts, invalid credentials, locked accounts and unconfirmed emails fail without revealing account existence. Validate access credentials before looking up the profile. |
| Session renewal | An eligible session has a short-lived access credential and a fixed maximum renewal window. A refresh is atomic and replaces its predecessor. Reuse closes the affected session and leaves unrelated sessions intact. Flutter serializes refresh calls and saves the replacement credentials together. |
| Current-device sign-out | Flutter shows confirmation and asks the server to revoke the current session when confirmed. Repeated revoke requests are safe. Both access and refresh from that session fail after commit. Other devices and an independent web session keep their sessions. Cancel leaves the current session active. |
| Offline and uncertain outcomes | The app stops authenticated requests on explicit local sign-out. If the revoke result is unknown, the UI states that server revocation has not been confirmed. A refresh response lost after rotation requires safe recovery through a fresh sign-in unless the approved contract defines a tested alternative. |
| Sign-up | A syntactically valid email request yields a generic confirmation. The user proves mailbox control before choosing a password. A duplicate completion preserves existing credentials and roles. |
| Password recovery | A confirmed local-password account can reset its password using a short-lived proof. Opening a link alone leaves account state intact. Invalid, cross-account, wrong-purpose and used proofs fail. A committed reset invalidates old credentials and all affected web and mobile sessions, including overlapping renewal. Another user's sessions stay valid. |
| Mobile links | Only the expected HTTPS host and flow-specific paths open the matching Flutter screen. Test with the app running, closed and absent, and with a link opened on a different device. A configured fallback gives the user a safe path when the link cannot open the app. |
| Regression and privacy | Current web routes and account ownership keep their behavior. Logs, crash reports and analytics omit passwords, access and refresh credentials, email proofs and sensitive URL parameters. Device credentials use platform-protected storage. |

The browser design currently uses 15-minute access tokens, a fixed 14-day refresh window and 30-minute recovery proofs. Treat these values as the compatibility baseline and record any change in the decision. [Current API](../../docs/api/sprint-01.md) · [Recovery specification](../005-account-recovery/spec.md)

## Approval record

| Decision | Owner | Evidence |
| --- | --- | --- |
| Adopt the Flutter amendment to `FR-IAM-01` | Team acceptance reported by the backend developer | Implementation conversation, 26 November 2026. The backend developer authorized implementation to proceed. |
| Implement the reviewed phased design and verify each phase | Backend developer | Same conversation. Scope is the mobile session design, shared lifecycle and verification checklist. |
| Verify Flutter storage, links, device flows and release contract | Mobile delivery | Device acceptance evidence gates release. |

Capture backend verification with HTTPS and isolated PostgreSQL and record the tested API revision. Android and iOS evidence records the tested Flutter revision and establishes platform callbacks, storage and UI behavior. [Phased plan](plan.md#ordered-delivery)
