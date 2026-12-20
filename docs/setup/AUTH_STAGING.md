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
| `Auth__Mobile__OpenIddictEnabled` | Defaults to false. Enables the new first-party custom grant at `/connect/token` on restart. Provision the mobile client and verify all release gates before enabling. |
| `Auth__RegisterMobileOpenIddictClient` | One-shot, explicit provisioning operation. Set true only for that process invocation, after the reviewed schema exists. Creates the `fanverse-mobile` public native client if absent; checks exact permissions if present. Process exits after registration. |
| `Auth__WebClientIds__0`, `Auth__WebClientIds__1`, … | Registered client IDs allowed to use organization staff-web policies. Empty configuration denies staff access. Previously minted tokens lacking the server-owned channel/client metadata require a fresh web login. |
| `Auth__Mobile__IssuanceEnabled` | Legacy opaque-token issuance; defaults to false. Leave false when switching new clients to the OpenIddict grant. |
| `Auth__Mobile__ValidationEnabled` | Legacy access, refresh and revocation; defaults to false. Keep true during any active legacy-session transition, then disable when those sessions have expired or been revoked. |
| `Auth__Mobile__AccountLinksEnabled` | Defaults to false. Enables native link routes in combination with the existing registration and recovery feature flags. |
| `Auth__Mobile__LoginAttemptsPerIp`, `Auth__Mobile__LoginAttemptsPerAccount`, `Auth__Mobile__LoginAttemptsTotal` | Per-instance limits of 120 per IP, 10 per normalized identifier and 600 total each minute by default. Test shared-NAT behavior and add shared ingress limits before enabling across replicas. |

Configure the host's HTTPS binding and certificate. If the deployment terminates TLS at a proxy, confirm how the application receives the original scheme from a trusted proxy before accepting the deployment. Exercise any shared rate limit with the deployed ingress. Omit raw credentials, verification query strings and authorization values from application and ingress logs.

The built-in test-user and test-client registration commands are Development-only. Provision the staging OIDC web clients with registered HTTPS callbacks and the permissions needed for the smoke test; configure the staff web-client allowlist. Run the official mobile registration operation separately. It requires the normal configured HTTPS issuer and signing/encryption material for the environment, and uses the existing OpenIddict database after reviewed migrations have been applied. Do not combine it with the local registration operations or permanently set the provisioning flag. The mobile client receives token and revocation endpoint permissions, the custom grant and the refresh grant. It has no redirect URIs or secret. [Mobile specification](../../specs/007-mobile-openiddict/spec.md#client-provisioning-and-rollout-design).

| Test account | Provisioning | Use in the smoke test |
|---|---|---|
| Fan A | Confirmed, staging-only mailbox. Use regular Fan access or an unprivileged account with no role. | Sign in on web and Flutter, check the same `userId`, update the profile, and verify logout and recovery. |
| Fan B | Separate confirmed, staging-only mailbox with the same access level. | Confirm that changing Fan A's profile or revoking Fan A's sessions leaves Fan B's profile and access intact. |
| New account | Fresh staging-only mailbox accessible to the tester. Complete the email proof before using it for sign-in. | Verify email delivery and registration on each channel. |

Use distinct mailboxes for signup and recovery test runs that require a fresh account. Share login credentials with testers through the team's approved secret-sharing channel. Record role and organization isolation evidence under [BE-03 Validate RBAC & Organization Isolation](https://app.clickup.com/t/z8rctey0xg).

The JSON endpoint `/openapi/v1.json` is mapped in Development. Share the checked-in [OpenAPI v1 contract](../api/auth-v1.openapi.yaml) or the `backend-api-v1` artifact from a successful GitHub Actions run when handing off staging.

## Browser OIDC acceptance run

1. Request `GET /.well-known/openid-configuration` on the staging HTTPS host. Check the certificate and match the issuer, authorization and token URLs to the deployment's browser client configuration. Request `GET /v1/me` without credentials and confirm `401`.
2. Request a web verification link to the designated test inbox. Confirm that the URL uses the staging issuer. Open it, choose and confirm a password, then sign in through the registered browser-flow client. Verify callback, state and PKCE code exchange.
3. Call `GET /v1/me` and update a permitted profile field. Sign in again and check the same `userId` and persisted values. Use a second account to verify its data stays separate.
4. Verify that the regular web client receives the expected access and ID tokens. If a legacy native OIDC client is provisioned with refresh permission, verify refresh and replacement for that client separately. For logout, close the browser confirmation once without submitting. Start again, confirm, check returned state and revoke the current grant using that client's credential. Verify that new API requests using that grant receive `401`. Where a refresh token was issued, verify renewal under that grant also fails. Start sign-in again and verify the browser asks for credentials. Keep a second signed-in session to verify its independent grant retains access.
5. Run the Release CI workflow on the staged commit. Require the PostgreSQL test suite to complete with zero skips. Record the artifact, run, issuer, verified browser callbacks and SMTP result. Omit credentials, cookies, proof links and raw tokens.

For rollback, retain confirmed accounts, persisted signing and encryption material, the Data Protection key ring and committed grant revocations. Review any schema rollback as a separate database operation. [Release design and rollback](../../specs/004-account-lifecycle/plan.md#deployment-decisions-and-rollback)

## Account recovery

Deploy the recovery-capable build to every issuer replica before enabling `Auth__PasswordRecovery__Enabled=true`. Restart the instances when changing the feature flag. Recovery uses the same `Auth__Registration__Smtp*` and `Auth__Registration__FromAddress` settings as registration. It can be enabled independently and requires the encrypted, persistent Data Protection key ring outside Development. Keep an identical issuer and shared key ring across replicas.

`Auth__PasswordRecovery__RequestsPerIpPerMinute` defaults to 120 for each recovery POST action per IP per instance. Recovery emails also have a separate limit of three admitted attempts per normalized address per ten minutes per instance. Put any shared limit at trusted ingress. Recovery email requests use an in-process queue, so a restart can discard pending messages. Monitor the recovery email failure and queue saturation warnings.

Exclude the query string for `/account/reset-password` from ingress and HTTP access logs. With two pre-existing sessions for one test account, request a recovery email, open the link, set the new password, and verify both old sessions fail while a second account still has access. Repeat with the verification page and form submission served by different replicas when staging uses more than one. [Recovery specification](../../specs/005-account-recovery/spec.md)

## Mobile staging and production gate

1. Back up the target database and apply the reviewed existing migrations before deploying. Verify the schema beside existing users, profile data and OpenIddict grants. The unified mobile grant requires no new schema. Use one consistent primary database for authorization checks and revocation. Register the native client and configure trusted web client IDs.
2. Use end-to-end HTTPS or a trusted proxy that preserves the correct scheme to the API and restricts direct access to the instance. Refuse cleartext credential requests at ingress. Confirm security controls with two replicas, disjoint shared NAT/accounts and shared ingress rate limits. The app-side counters are per process. Exclude auth request bodies, bearer headers and mobile email link query strings from ingress, access logs and traces.
3. For signed Flutter builds, publish `/.well-known/assetlinks.json` with the release Android package and SHA-256 signing fingerprints. Publish `/.well-known/apple-app-site-association` with the iOS team ID, bundle ID and exact mobile link paths. Serve both on the HTTPS issuer host. The respective app must declare that host and allow-list `/mobile/account/register/complete` and `/mobile/account/reset-password`. [Android App Links](https://developer.android.com/training/app-links/verify-applinks) · [Apple associated domains](https://developer.apple.com/documentation/xcode/supporting-associated-domains)
4. Use real staging mailboxes. Exercise signup link, reset link, cold start, already running, app absent, expired and cross-device links. On physical Android and iOS verify no browser opens during sign-in, secure storage is used, refresh is single-flight and the app handles lost refresh responses and offline logout.
5. Verify mobile `POST /connect/token` and `POST /connect/revoke`, refresh rotation and presenter binding, and that a current-device revoke takes effect across replicas. Verify logout-all and password reset invalidate the intended account's mobile sessions, web grants and stale browser authorization. Keep a second account active throughout. Verify overlapping signing keys and the shared Data Protection ring before rotation and check the scheduled cleanup keeps up with expiry volume.
6. Record backend and Flutter revisions, zero-skips results, certificate and issuer checks, actual mail delivery and the device acceptance outcomes. Keep production issuance disabled while any release gate is outstanding. [Verification checklist](../../specs/006-flutter-auth/verification.md)

For cutover, enable `Auth__Mobile__OpenIddictEnabled` on the approved deployment and stop legacy issuance with `Auth__Mobile__IssuanceEnabled=false`. Keep legacy validation/revocation until outstanding opaque sessions expire or are revoked, then disable it. For rollback, disable new OpenIddict mobile sign-in without disabling refresh/revocation of existing OpenIddict sessions. Legacy issuance can be restored only for a compatible client and approved rollback deployment; revoked sessions remain revoked. The additive schema can remain. The EF Down migration deletes mobile session data and is intended for a separately reviewed schema rollback.

## BE-05 verification on 27 November 2026

| Acceptance check | Evidence |
|---|---|
| Published contract and GitHub CI | The repository's latest `main` run completed successfully for `561928b7e7ae3ea19026cc57919dde08a8842f6b`. Its downloaded TRX records 35 passed and zero failed or skipped. The published OpenAPI file matches that commit's Git blob. [GitHub Actions run](https://github.com/HopeBit/FanVerse-BackEnd/actions/runs/45629870751) · [Published artifact](https://github.com/HopeBit/FanVerse-BackEnd/actions/runs/45629870751/artifacts/15029479482) |
| Updated contract | `python -m openapi_spec_validator docs/api/auth-v1.openapi.yaml` passed using `openapi-spec-validator` 0.7.2 in a temporary Python environment. The validated contract has 20 paths, including both browser registration forms, the Flutter session endpoints and Bearer authentication for both profile operations. [OpenAPI v1 contract](../api/auth-v1.openapi.yaml) |
| Local release checks for the updated working tree | `dotnet tool restore`, `dotnet tool run dotnet-ef -- --version`, `dotnet restore FanVerse.slnx` with `CI=true`, and `dotnet build FanVerse.slnx --configuration Release --no-restore` passed. The build reported one `AV0014` warning on the browser authorization controller and zero errors. `dotnet format whitespace FanVerse.slnx --verify-no-changes --no-restore` passed. `dotnet package list --project FanVerse.slnx --vulnerable --include-transitive --no-restore` reported no known vulnerable packages from the configured source. |
| Local integration report | `dotnet test FanVerse.slnx --configuration Release --no-build --logger 'trx;LogFileName=backend.trx' --results-directory <temporary-directory>` passed on local HTTPS with an isolated PostgreSQL 17 fixture. The TRX recorded 84 passed and zero failed or skipped. Coverage includes valid access, expired access, missing credentials, wrong issuer or audience, untrusted signature, role or account eligibility, profile isolation, and session revocation. [Login test matrix](../../specs/006-flutter-auth/login-test-cases.txt) |
| GitHub CI for the updated working tree | Pending a published revision. Backend CI triggers on a push to `main` or on a pull request. The run above covers the earlier pushed revision. |
| Staging endpoint, users and roles | Not run. `gh api repos/HopeBit/FanVerse-BackEnd/environments` and `gh api repos/HopeBit/FanVerse-BackEnd/deployments` showed no records. The issuer URL and access to the staging-only test accounts are needed for TLS, discovery, authenticated API and SMTP verification. The account matrix above is the provisioning checklist. |
