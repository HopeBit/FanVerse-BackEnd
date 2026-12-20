using System.Text.Json;
using System.Text.Json.Serialization;

namespace FanVerse.Api.Features.Profiles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateMeRequest
{
    public string? DisplayName
    {
        get;
        init => field = value ?? throw new JsonException("Display name must be a string.");
    }

    public string? Locale
    {
        get;
        init => field = value ?? throw new JsonException("Locale must be a string.");
    }
}

public sealed record MeResponse(Guid UserId, string? DisplayName, string? Locale);
