using OpenIddict.Abstractions;

namespace FanVerse.Api.Features.Authentication.Browser.Development;

internal static class LocalTestClientRegistration
{
    public static async Task RegisterAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        const string clientId = "fanverse-local";
        const string refreshPermission = OpenIddictConstants.Permissions.GrantTypes.RefreshToken;
        const string revocationPermission = OpenIddictConstants.Permissions.Endpoints.Revocation;
        const string endSessionPermission = OpenIddictConstants.Permissions.Endpoints.EndSession;
        var logoutCallback = new Uri("http://127.0.0.1:7777/signed-out");
        var existingClient = await manager.FindByClientIdAsync(clientId);
        if (existingClient is not null)
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await manager.PopulateAsync(descriptor, existingClient);
            var changed = descriptor.Permissions.Add(refreshPermission);
            changed |= descriptor.Permissions.Add(revocationPermission);
            changed |= descriptor.Permissions.Add(endSessionPermission);
            changed |= descriptor.PostLogoutRedirectUris.Add(logoutCallback);
            if (changed)
            {
                await manager.UpdateAsync(existingClient, descriptor);
            }

            return;
        }

        await manager.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ApplicationType = OpenIddictConstants.ApplicationTypes.Native,
            ClientType = OpenIddictConstants.ClientTypes.Public,
            ConsentType = OpenIddictConstants.ConsentTypes.Implicit,
            RedirectUris = { new Uri("http://127.0.0.1:7777/callback") },
            PostLogoutRedirectUris = { logoutCallback },
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                endSessionPermission,
                OpenIddictConstants.Permissions.Endpoints.Token,
                revocationPermission,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                refreshPermission,
                OpenIddictConstants.Permissions.ResponseTypes.Code
            }
        });
    }
}
