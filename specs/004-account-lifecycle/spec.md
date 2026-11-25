# Account registration and current-session sign-out

The developer authorized implementation against the existing Identity and OpenIddict code in the task conversation. The [authentication task](https://app.clickup.com/t/z8rcteumrp) tracks the work.

**Sign-out decision** The FanVerse developer and task decision owner approved current-session grant revocation and browser logout in the November 25 task conversation after reviewing both actions and the immediate API denial policy. The [Implement authentication task](https://app.clickup.com/t/z8rcteumrp) tracks the decision.

- Registration uses the existing browser sign-in flow. An antiforgery-protected form creates an unprivileged Identity account using a unique normalized email and a password. Duplicate submissions leave the existing account intact and use the same response as successful submissions. The current password-based sign-in policy applies to new accounts. Email ownership verification requires separate delivery infrastructure.
- The client uses `POST /connect/revoke` with an access or refresh token to revoke its current grant. The server validates the registered presenter before any mutation. Repeated requests are safe. Other grants for the same user stay usable. The API checks the authorization entry so a request started after revocation is committed denies an access token from the revoked grant. A request already authorized can finish.
- `GET /connect/logout` displays a confirmation page. An antiforgery-protected POST clears the Identity cookie. OpenIddict validates registered post-logout redirects and returns the client's state. The next authorization request requires sign-in after the browser session ends.

## Acceptance checks

- Register through the browser, sign in with the new credentials, and exchange a PKCE code. Check malformed input, password mismatch, duplicate email, an external return URL, and missing antiforgery protection.
- Preserve existing expiry, rotation, reuse detection, account eligibility, and presenter binding. Sign-out rejects future access and refresh for its grant, including after concurrent refresh. Verify repeat revocation, rotated refresh credentials, code-only sessions, unrelated grants, and cross-client requests.
- GET and POST without antiforgery preserve the session. A valid POST expires the cookie. Verify the registered redirect and state, reject an unregistered redirect, and require login on the next authorization request.
