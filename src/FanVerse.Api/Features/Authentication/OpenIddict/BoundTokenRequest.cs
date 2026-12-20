using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace FanVerse.Api.Features.Authentication.OpenIddict;

internal sealed class BoundTokenRequest : IOpenIddictServerHandler<ExtractTokenRequestContext>
{
    // Percent-encoding of valid Unicode credentials can exceed the old JSON body's bound.
    private const int MaximumBytes = 32768;

    public async ValueTask HandleAsync(ExtractTokenRequestContext context)
    {
        var request = context.Transaction.GetHttpRequest()!;
        if (request.ContentLength > MaximumBytes)
        {
            var response = request.HttpContext.Response;
            response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            response.Headers.CacheControl = "no-store";
            response.Headers.Pragma = "no-cache";
            await response.WriteAsJsonAsync(new { error = "invalid_request" }, context.CancellationToken);
            context.HandleRequest();
            return;
        }

        var features = request.HttpContext.Features;
        if (features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
        {
            bodyLimit.MaxRequestBodySize = Math.Min(bodyLimit.MaxRequestBodySize ?? MaximumBytes, MaximumBytes);
        }

        features.Set<IFormFeature>(new FormFeature(request, new FormOptions
        {
            ValueCountLimit = 16,
            KeyLengthLimit = 128,
            ValueLengthLimit = MaximumBytes
        }));

        if (HttpMethods.IsPost(request.Method) && MediaTypeHeaderValue.TryParse(request.ContentType, out var mediaType) &&
            string.Equals(mediaType.MediaType.Value, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                await request.ReadFormAsync(context.CancellationToken);
            }
            catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                request.HttpContext.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                request.HttpContext.Response.Headers.CacheControl = "no-store";
                request.HttpContext.Response.Headers.Pragma = "no-cache";
                context.HandleRequest();
            }
            catch (InvalidDataException)
            {
                context.Reject(Errors.InvalidRequest);
            }
        }
    }
}
