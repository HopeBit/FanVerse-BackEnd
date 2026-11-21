# Account registration and sign-out plan

1. Use `UserManager<ApplicationUser>` and the existing email and username database constraints for registration. Use an MVC form with antiforgery and return to the existing sign-in flow. Keep account roles server-controlled.
2. Enable the OpenIddict revocation endpoint and extend its handling to revoke the bound grant. Keep the regular token validation pipeline for other endpoints. Check presenter binding before any replay side effect. Allow a redeemed refresh credential from its own client to close the corresponding grant.
3. Enable OpenIddict end-session passthrough and clear the Identity browser cookie only after explicit antiforgery-protected confirmation. Keep local fallback navigation and post-logout redirect validation separate.
4. Verify the browser and protocol paths on the existing disposable PostgreSQL fixture. Update the API reference once the routes are verified. The changes use the existing Identity and OpenIddict schema.
