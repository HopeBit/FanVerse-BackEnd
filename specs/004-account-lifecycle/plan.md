# Account registration and sign-out plan

1. Use `UserManager<ApplicationUser>` and the existing email and username database constraints for registration. Use an MVC form with antiforgery and return to the existing sign-in flow. Keep account roles server-controlled.
2. First make repeated and concurrent grant revocation safe in the existing store. Use OpenIddict's revocation and end-session endpoints. Validate the presenter before handling a redeemed token or applying any revocation side effect. Revoke the bound authorization idempotently and read committed grant status during API bearer validation, including across replicas. Measure the additional database access and verify that a status lookup failure prevents a protected operation.
3. Enable OpenIddict end-session passthrough. Use an antiforgery-protected logout confirmation POST for the Identity cookie and let OpenIddict validate the client callback.
4. Verify the browser and protocol paths on the existing disposable PostgreSQL fixture. Update the API reference once the routes are verified. The changes use the existing Identity and OpenIddict schema.

- Preserve revoked grants during a sign-out rollback. Keep API grant validation active while access tokens issued under the immediate revocation contract can still be presented.
