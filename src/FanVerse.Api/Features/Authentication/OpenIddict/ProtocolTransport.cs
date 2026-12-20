namespace FanVerse.Api.Features.Authentication.OpenIddict;

public static class ProtocolTransport
{
    public static IApplicationBuilder UseStrictTokenTransport(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (!context.Request.IsHttps &&
                (context.Request.Path.StartsWithSegments("/connect/token", StringComparison.OrdinalIgnoreCase) ||
                    context.Request.Path.StartsWithSegments("/connect/revoke", StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsJsonAsync(new { error = "invalid_request", error_description = "HTTPS is required." });
                return;
            }

            await next(context);
        });
}
