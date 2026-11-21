using OpenIddict.Abstractions;

namespace FanVerse.Api.Authentication;

internal static class LocalTestClientRegistration
{
    public static async Task RegisterAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();

        const string clientId = "fanverse-local";
        const string refreshPermission = OpenIddictConstants.Permissions.GrantTypes.RefreshToken;
        var existingClient = await manager.FindByClientIdAsync(clientId);
        if (existingClient is not null)
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await manager.PopulateAsync(descriptor, existingClient);
            if (descriptor.Permissions.Add(refreshPermission))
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
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                refreshPermission,
                OpenIddictConstants.Permissions.ResponseTypes.Code
            }
        });
    }
}
