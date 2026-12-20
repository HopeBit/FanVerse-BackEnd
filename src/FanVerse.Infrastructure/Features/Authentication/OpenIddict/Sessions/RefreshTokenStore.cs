using FanVerse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OpenIddict.Abstractions;
using OpenIddict.Core;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Abstractions.OpenIddictExceptions;

namespace FanVerse.Infrastructure.Features.Authentication.OpenIddict.Sessions;

public sealed class RefreshTokenStore(IServiceScopeFactory scopeFactory)
{
    public enum RedemptionResult
    {
        Redeemed,
        AlreadyRedeemed,
        ConcurrencyConflict,
        Invalid
    }

    public async ValueTask<RedemptionResult> RedeemAsync(string tokenId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Isolate any failed EF mutation from token issuance and authorization revocation.
        await using var scope = scopeFactory.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<OpenIddictTokenManager<OpenIddictEntityFrameworkCoreToken>>();
        var token = await tokens.FindByIdAsync(tokenId, cancellationToken);
        if (token is null)
        {
            return RedemptionResult.Invalid;
        }

        if (await tokens.HasStatusAsync(token, Statuses.Redeemed, cancellationToken))
        {
            return RedemptionResult.AlreadyRedeemed;
        }

        if (!await tokens.HasStatusAsync(token, Statuses.Valid, cancellationToken))
        {
            return RedemptionResult.Invalid;
        }

        token.Status = Statuses.Redeemed;
        token.RedemptionDate ??= now.UtcDateTime;

        try
        {
            // UpdateAsync preserves the EF concurrency check and surfaces its exception.
            await tokens.UpdateAsync(token, cancellationToken);
            return RedemptionResult.Redeemed;
        }
        catch (ConcurrencyException)
        {
            return RedemptionResult.ConcurrencyConflict;
        }
    }

    public async ValueTask<bool> RevokeAuthorizationAsync(string authorizationId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var authorizations = scope.ServiceProvider
            .GetRequiredService<OpenIddictAuthorizationManager<OpenIddictEntityFrameworkCoreAuthorization>>();
        var store = scope.ServiceProvider
            .GetRequiredService<IOpenIddictAuthorizationStore<OpenIddictEntityFrameworkCoreAuthorization>>();
        // Load a scope-local entity so this write cannot mutate OpenIddict's shared cached entity.
        var authorization = await store.FindByIdAsync(authorizationId, cancellationToken);
        if (authorization is null)
        {
            return false;
        }

        if (await authorizations.HasStatusAsync(authorization, Statuses.Revoked, cancellationToken))
        {
            return true;
        }

        authorization.Status = Statuses.Revoked;
        try
        {
            await authorizations.UpdateAsync(authorization, cancellationToken);
        }
        catch (ConcurrencyException)
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var alreadyRevoked = await db.Set<OpenIddictEntityFrameworkCoreAuthorization>()
                .AnyAsync(grant => grant.Id == authorizationId && grant.Status == Statuses.Revoked, cancellationToken);
            if (!alreadyRevoked)
            {
                throw;
            }
        }

        return true;
    }
}
