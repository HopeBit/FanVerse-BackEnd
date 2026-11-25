# FanVerse authentication staging

Use this runbook with the [API guide](../api/sprint-01.md) and [OpenAPI v1 contract](../api/auth-v1.openapi.yaml). Record the staged commit, HTTPS issuer, registered callbacks, smoke-test result and CI run in [BE-05](https://app.clickup.com/t/z8rctey0xj).

## Environment configuration

Use a dedicated PostgreSQL database, test mailboxes and staging-only credentials. Supply secret values through the deployment's secret store. The app serves protocol routes from the configured HTTPS issuer. The example names here refer to environment variables.

| Setting | Value supplied by the deployment owner |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | Use `Production` for the staging instance that rehearses production registration. The current durable Data Protection requirement is enabled by the `Production` environment when registration is on. |
| `Auth__Issuer` | Canonical, externally reachable HTTPS base URL for this instance. Use that same URL for discovery, browser login and email verification links. |
| `ConnectionStrings__DefaultConnection` | Connection to the dedicated staging PostgreSQL database. Apply the reviewed EF migrations separately before starting the instance. |
| `Auth__Certificates__Signing__Path`, `Auth__Certificates__Signing__Password` | Mounted staging-only signing PKCS#12 certificate and its secret. |
| `Auth__Certificates__Encryption__Path`, `Auth__Certificates__Encryption__Password` | Mounted staging-only encryption PKCS#12 certificate and its secret. |
| `Auth__Registration__Enabled` | `true` for the email-first registration acceptance run. |
| `Auth__Registration__SmtpHost`, `Auth__Registration__SmtpPort` | Provider's authenticated STARTTLS endpoint. The default port is 587. |
| `Auth__Registration__SmtpUsername`, `Auth__Registration__SmtpPassword`, `Auth__Registration__FromAddress` | Provider credentials and a verified staging sender address. |
| `Auth__Registration__RequestsPerIpPerMinute` | Default 600 for each registration action per IP per application instance. The in-process link sender also allows three attempts per normalized email per ten minutes. |
| `Auth__DataProtection__KeysPath`, `Auth__DataProtection__CertificatePath`, `Auth__DataProtection__CertificatePassword` | Persistent key directory and certificate with private key for the `Production` registration path. Use the same key ring and certificate across replicas. |

Configure the host's HTTPS binding and certificate. If the deployment terminates TLS at a proxy, confirm how the application receives the original scheme from a trusted proxy before accepting the deployment. Exercise any shared rate limit with the deployed ingress. Omit raw credentials, verification query strings and authorization values from application and ingress logs.

The built-in test-user and test-client registration commands are Development-only. Use reviewed provisioning for staging. Record each native public client's ID, exact Android/iOS login and logout callbacks, and its authorization code, refresh, revocation and end-session permissions. Use the email registration flow for a confirmed self-service test account and a second account for isolation checks. Share fixture credentials privately with testers. Review access for additional test roles with the owners of [BE-03](https://app.clickup.com/t/z8rctey0xg).

The JSON endpoint `/openapi/v1.json` is mapped in Development. Share the checked-in [OpenAPI v1 contract](../api/auth-v1.openapi.yaml) or the `backend-api-v1` artifact from a successful GitHub Actions run when handing off staging.

## Acceptance run

1. Request `GET /.well-known/openid-configuration` on the staging HTTPS host. Check the certificate, issuer, authorization and token URLs against the exact values given to Flutter. Request `GET /v1/me` without credentials and confirm `401`.
2. Request a verification link to the designated test inbox. Confirm that the URL uses the staging issuer. Open it, choose and confirm a password, then sign in using the system browser from the staging app. Verify that the registered login callback, state check, and PKCE code exchange work on both mobile platforms.
3. Call `GET /v1/me` and update a permitted profile field. Sign in again and check the same `userId` and persisted values. Use a second account to verify its data stays separate.
4. Refresh once and verify the returned replacement tokens work. For the logout check, use a valid session and close the browser confirmation once without submitting. Start again, confirm, check returned state and revoke the current grant. Verify that new API requests using that grant receive `401` and its refresh token cannot be renewed. Start sign-in again and verify the browser asks for credentials. Repeat with a second signed-in session to verify it retains access.
5. Run the Release CI workflow on the staged commit. Require the PostgreSQL test suite to complete with zero skips. Link the downloadable artifact, CI run and staging issuer to BE-05. Record the two mobile callbacks and the SMTP result without including credentials, cookies, proof links or raw tokens.

For rollback, retain confirmed accounts, persisted signing and encryption material, the Data Protection key ring and committed grant revocations. Review any schema rollback as a separate database operation. [Release design and rollback](../../specs/004-account-lifecycle/plan.md#deployment-decisions-and-rollback)
