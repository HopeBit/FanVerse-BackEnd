# Account recovery by email

**Status** Approved by Atta Alarayshi, FanVerse backend developer and authorized reviewer, in the account-recovery implementation conversation. The approval covers this specification and the [implementation plan](plan.md#approved-design). [Related account lifecycle task](https://app.clickup.com/t/z8rcteumrp)

Build on FanVerse's existing system-browser sign-in and email-first registration. The recovery design supports secure sign-in under `FR-IAM-01`, protects credentials in transit under `NFR-03`, and preserves the session-revocation boundary relevant to `SEC-09`. The supplied SRS leaves the recovery mechanism to this design. [Traceability](../../docs/requirements/TRACEABILITY.md) · [Account lifecycle](../004-account-lifecycle/spec.md)

## User flow

1. On the FanVerse sign-in page, the user selects **Forgot password?** and enters an email address. A well-formed request shows the same confirmation for registered, unknown, unconfirmed and rate-suppressed addresses. Only a confirmed, eligible account with a local password can receive a reset link.
2. FanVerse sends a link to the account's stored, confirmed email. The link points to the configured HTTPS issuer and expires after 30 minutes. The user can open it on any device and enter their new password twice in the browser. Opening the link alone leaves the account and sessions intact.
3. Submitting a valid link and new password changes the password, invalidates outstanding reset links and ends the account's existing sessions across devices. FanVerse notifies the account's email address that the password changed. The user starts sign-in again through the normal browser and PKCE flow.

The Figma recovery flow shows a code-entry screen. The proposed email link uses the same user journey as registration, where mailbox access is proved before setting a password. Product and mobile review can adapt the recovery screens to email entry, check email and choose a new password. SMS, numeric OTP, authenticated password change, profile expansion and organization permissions are outside this slice. [OWASP Forgot Password](https://cheatsheetseries.owasp.org/cheatsheets/Forgot_Password_Cheat_Sheet.html)

## Browser contract

| Route | Observable behavior |
| --- | --- |
| `GET /account/forgot-password` | Render an email form and antiforgery token. |
| `POST /account/forgot-password` | Accept a bounded email value and antiforgery token. Redirect well-formed requests to the generic confirmation. Return `400` for malformed input or failed antiforgery, and `429` for the per-IP limit. Shared delivery intake saturation can return an address-independent `503`. |
| `GET /account/reset-password` | Accept a bounded account ID and reset token from the issuer's email link. Render the reset form for a valid link, or return a generic `400` and offer a fresh request. |
| `POST /account/reset-password` | Revalidate the token, account and antiforgery proof. Apply the normal Identity password policy and require matching passwords. Redirect on success. Return a generic `400` for unusable links, show password validation errors for a valid link, and return `429` on the per-IP limit. A failed security-state write produces a retryable error. |

The forms are anonymous and served from the issuer. Recovery pages use `Cache-Control: no-store` and `Referrer-Policy: no-referrer`. Form actions and redirects omit reset credentials. Application and ingress logs omit the recovery query string, account email, reset token and password. Recovering one account leaves its email, profile, roles and sign-in eligibility intact. A reset does not clear a temporary account lockout. The endpoints issue neither Identity cookies nor application tokens.

## Acceptance and proposed tests

| Test | Expected result |
| --- | --- |
| Valid recovery | A confirmed account receives the captured message and can sign in with the new password. The old password fails. A simulated email scanner opening the link does not consume it. |
| Account privacy and abuse | Existing, unknown and unconfirmed addresses get the same well-formed HTTP response. A blocked SMTP stub does not delay responses. Repeated requests for the same normalized address are suppressed without revealing eligibility. The per-IP limit applies across addresses. |
| Proof boundaries | Expired, modified, replayed, cross-account and sign-up proofs are rejected. A failed antiforgery check or password validation leaves stored credentials and sessions intact. |
| Single committed change | Two simultaneous valid completions for one account can commit at most one password change. A revocation write failure leaves the old password and sessions intact. |
| Session isolation | After the reset commits, the target account's old browser cookies, authorization codes, access tokens and refresh tokens fail. This also holds for code-only grants and a refresh or code exchange in flight. Another account keeps its sessions. Fresh sign-in for the recovered account works. |
| Delivery and configuration | SMTP failure exposes no account-specific response and a later request can retry. Recovery links work across replicas sharing deployment keys. A notification delivery failure after commit does not undo recovery. |
