# Account registration and current-session sign-out

The developer authorized implementation against the existing Identity and OpenIddict code in the task conversation. The [authentication task](https://app.clickup.com/t/z8rcteumrp) tracks the work.

- Registration uses the existing browser sign-in flow. An antiforgery-protected form creates an unprivileged Identity account using a unique normalized email and a password. Duplicate submissions leave the existing account intact and use the same response as successful submissions. The current password-based sign-in policy applies to new accounts. Email ownership verification requires separate delivery infrastructure.
- The client revokes the current grant at `POST /connect/revoke` with its refresh token or access token. The server verifies the registered presenter and scope of the grant. Repeating the request is safe. Other grants for the same account remain usable. Already-issued access tokens can remain usable until their 15-minute expiration under the existing API validation policy.
- The browser uses `GET /connect/logout` for confirmation and an antiforgery-protected POST to clear the Identity cookie. OpenIddict validates registered post-logout redirects and returns the client's state. The next authorization request requires sign-in when the browser session has ended.

## Acceptance checks

- Register through the browser, sign in with the new credentials, and exchange a PKCE code. Check malformed input, password mismatch, duplicate email, an external return URL, and missing antiforgery protection.
- Revoke the current grant twice, reject subsequent refresh, and keep a separate grant usable. Check a rotated refresh token, a token from another client, and code-only sign-in using its access token.
- Confirm that a GET or a POST without antiforgery leaves the browser signed in. Confirm that a valid POST removes the cookie and rejects an unregistered redirect.
