namespace FanVerse.Application.Profiles;

public sealed record UserProfile(Guid UserId, string? DisplayName, string? Locale);
