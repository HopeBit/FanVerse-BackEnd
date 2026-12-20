namespace FanVerse.Application.Features.Profiles;

public sealed record UserProfile(Guid UserId, string? DisplayName, string? Locale);
