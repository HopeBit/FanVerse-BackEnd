# Production account registration and authentication lifecycle

**Registration decision** The FanVerse developer and task decision owner approved the email-first registration flow in the November 24 task conversation, in the reply accepting password selection after verification. This decision applies to registration and its confirmed-email sign-in requirement. The [Implement authentication task](https://app.clickup.com/t/z8rcteumrp) tracks the work.

**Sign-out decision** The FanVerse developer and task decision owner approved current-session grant revocation and browser logout in the November 25 task conversation after reviewing both actions and the immediate API denial policy. The [Implement authentication task](https://app.clickup.com/t/z8rcteumrp) tracks the decision.

**Remaining review** The wider production release plan is proposed.

The design extends the existing Identity and OpenIddict setup in [ADR-004](../../docs/architecture/DECISIONS.md#adr-004--fanverse-hosted-token-issuance-with-openiddict). It addresses registration and sign-in under `FR-IAM-01` and the deny-by-default requirement in `NFR-04`. Release configuration supports the issuer portion of `DEC-04`. The revoked-session check prepares the API for the privileged revocation case in `SEC-09`.

## Registration

The sign-in page links to an email-first registration form. A valid submission returns the same public response for new and existing addresses. Users prove they control a new address with an expiring link sent to that address. A browser may open the link and display the password form. An antiforgery-protected POST validates the proof, checks the password and its confirmation, and creates an unprivileged, email-confirmed Identity account. The existing normalized email and username constraints arbitrate concurrent submissions. A retry or an existing account collision leaves the stored credentials and roles intact.

After account creation, the user signs in through the existing browser flow. An email link opens a fresh FanVerse page on the configured HTTPS issuer. The user returns to the originating app to continue sign-in. This works when a link opens on a different device and keeps OAuth state and the PKCE verifier with the originating client. The app uses a fresh authorization request when that flow has expired.

## Sign-in and session lifecycle

- Identity requires a confirmed email before sign-in and grant exchange. Existing production accounts must be inventoried before enabling the requirement. Unknown account provenance requires a reviewed confirmation or recovery decision.
- Keep Authorization Code with PKCE S256, the `fanverse-api` audience, and 15-minute access tokens. Eligible native clients continue to receive rotating refresh tokens with a fixed 14-day deadline and no reuse grace period.
- The client uses `POST /connect/revoke` with an access or refresh token to revoke its current grant. The server validates the registered presenter before any mutation. Repeated requests are safe. Other grants for the same user stay usable. The API checks the authorization entry so a request started after revocation is committed denies an access token from the revoked grant. A request already authorized can finish.
- `GET /connect/logout` displays a confirmation page. An antiforgery-protected POST clears the Identity cookie. OpenIddict validates registered post-logout redirects and returns the client's state. The next authorization request requires sign-in after the browser session ends.

## Acceptance checks

| Area | Expected behavior |
|---|---|
| Registration | Receive a link, open it without creating an account, submit a valid password, sign in, exchange a PKCE code, and call `/v1/me`. |
| Verification and duplicates | Reject expired, altered, or cross-address proofs, bad input, and missing antiforgery. Duplicate and concurrent submissions leave at most one account and preserve its original credentials and roles. Public responses for repeated or existing email submissions stay generic. |
| Delivery and abuse | Recover from a transient delivery failure with a bounded resend flow. Throttle registration, link requests, and sign-in. Exercise these controls with the configured production ingress. |
| Sign-in and API | Reject unconfirmed or locked accounts, invalid credentials, invalid callbacks and PKCE, and expired, wrong-issuer, wrong-audience, or invalidly signed tokens. Verify an authenticated user can still read and update their own profile. |
| Refresh and revocation | Preserve existing expiry, rotation, reuse detection, account eligibility, and presenter binding. Sign-out rejects future access and refresh for its grant, including after concurrent refresh. Verify repeat revocation, rotated refresh credentials, code-only sessions, unrelated grants, and cross-client requests. |
| Browser logout | GET and POST without antiforgery preserve the session. A valid POST expires the cookie. Verify the registered redirect and state, reject an unregistered redirect, and require login on the next authorization request. |
| Production startup | Exercise HTTPS, persistent protected Data Protection keys across restarts, issued token validation across key rotation, and rejection of missing or invalid required production configuration. |
