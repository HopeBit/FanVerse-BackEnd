using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.Api.Features.Authentication.Mobile.SignIn;

public static class MobileClientRegistration
{
    public static async Task RegisterAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = MobileLoginGrant.ClientId,
            ClientType = ClientTypes.Public,
            ApplicationType = ApplicationTypes.Native,
            DisplayName = "FanVerse Flutter",
            Permissions =
            {
                Permissions.Endpoints.Token,
                Permissions.Endpoints.Revocation,
                Permissions.Prefixes.GrantType + MobileLoginGrant.GrantType,
                Permissions.GrantTypes.RefreshToken
            }
        };

        var existing = await manager.FindByClientIdAsync(MobileLoginGrant.ClientId);
        if (existing is null)
        {
            await manager.CreateAsync(descriptor);
            return;
        }

        var registered = new OpenIddictApplicationDescriptor();
        await manager.PopulateAsync(registered, existing);
        if (registered.ClientType != descriptor.ClientType || registered.ApplicationType != descriptor.ApplicationType ||
            !registered.Permissions.SetEquals(descriptor.Permissions) || registered.RedirectUris.Count != 0 ||
            registered.PostLogoutRedirectUris.Count != 0 || !string.IsNullOrEmpty(registered.ClientSecret))
        {
            throw new InvalidOperationException("The existing mobile client registration conflicts with the approved permissions.");
        }
    }
}
