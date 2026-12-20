using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FanVerse.Api.Features.Authentication.Mobile.SignIn;
using FanVerse.Api.Features.Organizations.Authorization;
using FanVerse.Application.Features.Authentication.Mobile.Sessions;
using FanVerse.Application.Features.Organizations;
using FanVerse.Domain.Features.Organizations;
using FanVerse.Infrastructure.Features.Authentication.Identity;
using FanVerse.Infrastructure.Features.Organizations;
using FanVerse.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using static FanVerse.IntegrationTests.Fixtures.HttpsTestApp;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace FanVerse.IntegrationTests.Features.Organizations;

public sealed class OrganizationAuthorizationTests
{
    private const string ClientId = "fanverse-org-authorization-fixture";
    private const string Callback = "https://client.example.test/callback";
    private const string Email = "organization-fixture@example.test";
    private const string Password = "Fixture-Organization!45";

    [Theory]
    [InlineData(OrganizationPermission.EditEventDraft, OrganizationRole.OrganizerEditor)]
    [InlineData(OrganizationPermission.PublishEvent, OrganizationRole.OrganizerManager)]
    [InlineData(OrganizationPermission.ReviewVolunteerApplication, OrganizationRole.OrganizerManager)]
    [InlineData(OrganizationPermission.ReadOrganizerMetrics, OrganizationRole.OrganizerManager)]
    [InlineData(OrganizationPermission.ReadCampaignMetrics, OrganizationRole.SponsorManager)]
    [InlineData((OrganizationPermission)0, null)]
    public void RequiredRole_UsesTheExplicitMappingAndRejectsUnknownOperations(OrganizationPermission permission,
        OrganizationRole? expected)
    {
        Assert.Equal(expected, OrganizationPermissions.RequiredRole(permission));
    }

    [PostgresFact]
    public async Task StaffPolicy_RequiresWebCredentialsAndRechecksTheOwningOrganizationsCurrentRole()
    {
        using var certificate = CreateCertificate();
        var builder = CreateBuilder(certificate, "fanverse_org_authz_test", configure: configuration =>
            configuration["Auth:Mobile:OpenIddictEnabled"] = "true");
        builder.Configuration["Auth:Mobile:IssuanceEnabled"] = "true";
        builder.Configuration["Auth:Mobile:ValidationEnabled"] = "true";
        builder.Configuration["Auth:WebClientIds:0"] = ClientId;
        builder.Services.AddScoped<IOrganizationMembershipStore, OrganizationMembershipStore>();
        builder.Services.AddOrganizationAuthorization();

        await using var app = builder.Build();
        var (first, second, other, actorId) = await SeedAsync(app.Services);
        await MobileClientRegistration.RegisterAsync(app.Services);
        var firstResource = Guid.NewGuid();
        var secondResource = Guid.NewGuid();
        var otherResource = Guid.NewGuid();
        var owners = new Dictionary<Guid, Guid>
        {
            [firstResource] = first,
            [secondResource] = second,
            [otherResource] = other
        };
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapControllers();

        // This endpoint exists only in the fixture. Its resource lookup imitates the scope a real owner must supply.
        app.MapGet("/__tests/organizations/{permission}/{resourceId:guid}", async (OrganizationPermission permission,
            Guid resourceId, ClaimsPrincipal actor, IAuthorizationService authorization, ApplicationDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!owners.TryGetValue(resourceId, out var ownerId) ||
                !Guid.TryParse(actor.GetClaim(Claims.Subject), out var userId) ||
                !await db.Set<OrganizationMembership>().AnyAsync(membership => membership.UserId == userId &&
                    membership.OrganizationId == ownerId && membership.RevokedAt == null, cancellationToken))
            {
                return Results.NotFound();
            }

            var allowed = await authorization.AuthorizeAsync(actor, ownerId, new OrganizationPermissionRequirement(permission));
            return allowed.Succeeded ? Results.NoContent() : Results.StatusCode(StatusCodes.Status403Forbidden);
        }).RequireAuthorization(OrganizationAuthorizationExtensions.StaffWebPolicy);

        await app.StartAsync();
        var address = GetAddress(app);
        using var browser = CreateClient(address, certificate, useCookies: true);
        using var api = CreateClient(address, certificate, useCookies: false);
        using var mobile = CreateClient(address, certificate, useCookies: false);
        using var native = CreateClient(address, certificate, useCookies: false);
        var editFirst = Path(OrganizationPermission.EditEventDraft, firstResource);
        var publishFirst = Path(OrganizationPermission.PublishEvent, firstResource);
        var publishSecond = Path(OrganizationPermission.PublishEvent, secondResource);

        using var anonymous = await api.GetAsync(editFirst);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var accessToken = await SignInWebAsync(browser, api);
        using var cookieOnly = await browser.GetAsync(editFirst);
        Assert.Equal(HttpStatusCode.Unauthorized, cookieOnly.StatusCode);
        using var mobileSignIn = await mobile.PostAsJsonAsync("/v1/auth/sessions", new { email = Email, password = Password });
        Assert.Equal(HttpStatusCode.Created, mobileSignIn.StatusCode);
        var mobileCredentials = (await mobileSignIn.Content.ReadFromJsonAsync<MobileSessionCredentials>())!;
        mobile.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mobileCredentials.AccessToken);
        using var mobileProfile = await mobile.GetAsync("/v1/me");
        Assert.Equal(HttpStatusCode.OK, mobileProfile.StatusCode);
        using var mobileStaff = await mobile.GetAsync(editFirst);
        Assert.Equal(HttpStatusCode.Unauthorized, mobileStaff.StatusCode);

        using var nativeSignIn = await native.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = "fanverse-mobile",
            ["grant_type"] = "urn:fanverse:grant-type:mobile-login",
            ["email"] = Email,
            ["password"] = Password,
            ["scope"] = "offline_access"
        }));
        Assert.Equal(HttpStatusCode.OK, nativeSignIn.StatusCode);
        var nativeTokens = await nativeSignIn.Content.ReadFromJsonAsync<JsonElement>();
        native.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", nativeTokens.GetProperty("access_token").GetString());
        using var nativeProfile = await native.GetAsync("/v1/me");
        Assert.Equal(HttpStatusCode.OK, nativeProfile.StatusCode);
        Assert.Equal(actorId, (await nativeProfile.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userId").GetGuid());
        using var nativeStaff = await native.GetAsync(editFirst);
        Assert.Equal(HttpStatusCode.Forbidden, nativeStaff.StatusCode);

        api.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var webProfile = await api.GetAsync("/v1/me");
        Assert.Equal(HttpStatusCode.OK, webProfile.StatusCode);
        Assert.Equal(await nativeProfile.Content.ReadAsStringAsync(), await webProfile.Content.ReadAsStringAsync());
        await AssertStatusAsync(editFirst, HttpStatusCode.NoContent);
        builder.Configuration["Auth:WebClientIds:0"] = "unapproved-web-client";
        await AssertStatusAsync(editFirst, HttpStatusCode.Forbidden);
        builder.Configuration["Auth:WebClientIds:0"] = ClientId;
        await AssertStatusAsync(publishFirst, HttpStatusCode.Forbidden);
        await AssertStatusAsync(publishSecond, HttpStatusCode.NoContent);
        await AssertStatusAsync(Path(OrganizationPermission.ReadCampaignMetrics, secondResource), HttpStatusCode.Forbidden);
        await AssertStatusAsync(Path((OrganizationPermission)0, secondResource), HttpStatusCode.Forbidden);

        using var hidden = await api.GetAsync(Path(OrganizationPermission.PublishEvent, otherResource));
        using var absent = await api.GetAsync(Path(OrganizationPermission.PublishEvent, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(absent.StatusCode, hidden.StatusCode);
        Assert.Equal(await absent.Content.ReadAsStringAsync(), await hidden.Content.ReadAsStringAsync());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var membership = await db.Set<OrganizationMembership>().Include(item => item.Roles)
                .SingleAsync(item => item.OrganizationId == first && item.UserId == actorId);
            membership.RevokeRole(OrganizationRole.OrganizerEditor, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        await AssertStatusAsync(editFirst, HttpStatusCode.Forbidden);
        await AssertStatusAsync(publishSecond, HttpStatusCode.NoContent);

        using var revoke = await api.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["token"] = accessToken,
            ["token_type_hint"] = TokenTypeHints.AccessToken
        }));
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        await AssertStatusAsync(publishSecond, HttpStatusCode.Unauthorized);

        async Task AssertStatusAsync(string path, HttpStatusCode status)
        {
            using var response = await api.GetAsync(path);
            Assert.Equal(status, response.StatusCode);
        }
    }

    private static string Path(OrganizationPermission permission, Guid id) => $"/__tests/organizations/{permission}/{id}";

    private static async Task<(Guid First, Guid Second, Guid Other, Guid Actor)> SeedAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<ApplicationDbContext>();
        Assert.True(await db.Database.EnsureCreatedAsync());
        var users = provider.GetRequiredService<UserManager<ApplicationUser>>();
        var actor = new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(actor, Password)).Succeeded);

        var first = new Organization(Guid.NewGuid());
        var second = new Organization(Guid.NewGuid());
        var other = new Organization(Guid.NewGuid());
        var editor = new OrganizationMembership(first.Id, actor.Id);
        editor.GrantRole(OrganizationRole.OrganizerEditor);
        var manager = new OrganizationMembership(second.Id, actor.Id);
        manager.GrantRole(OrganizationRole.OrganizerManager);
        db.AddRange(first, second, other, editor, manager);
        await db.SaveChangesAsync();

        await provider.GetRequiredService<IOpenIddictApplicationManager>().CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = ClientId,
            ClientType = ClientTypes.Public,
            ApplicationType = ApplicationTypes.Web,
            ConsentType = ConsentTypes.Implicit,
            RedirectUris = { new Uri(Callback) },
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.Revocation,
                Permissions.GrantTypes.AuthorizationCode, Permissions.ResponseTypes.Code
            }
        });
        return (first.Id, second.Id, other.Id, actor.Id);
    }

    private static async Task<string> SignInWebAsync(HttpClient browser, HttpClient api)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var authorize = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = ClientId,
            ["redirect_uri"] = Callback,
            ["response_type"] = ResponseTypes.Code,
            ["scope"] = Scopes.OpenId,
            ["code_challenge"] = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))),
            ["code_challenge_method"] = CodeChallengeMethods.Sha256
        });
        using var challenge = await browser.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        var login = challenge.Headers.Location!;
        using var page = await browser.GetAsync(login.PathAndQuery);
        var form = await ReadHiddenFieldsAsync(page);
        form["Email"] = Email;
        form["Password"] = Password;
        using var signIn = await browser.PostAsync(login.AbsolutePath, new FormUrlEncodedContent(form));
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        using var consent = await browser.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, consent.StatusCode);
        var callback = consent.Headers.Location!;
        Assert.Equal(Callback, callback.GetLeftPart(UriPartial.Path));
        var parameters = QueryHelpers.ParseQuery(callback.Query);

        using var token = await api.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.AuthorizationCode,
            ["client_id"] = ClientId,
            ["redirect_uri"] = Callback,
            ["code_verifier"] = verifier,
            ["code"] = parameters["code"].ToString()
        }));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        return (await token.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("access_token").GetString()!;
    }

    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(TestConnectionVariable)))
            {
                Skip = $"Set {TestConnectionVariable} to an isolated PostgreSQL test server.";
            }
        }
    }
}
