namespace FanVerse.Application.Features.Profiles;

public sealed class ProfilePatch
{
    public const int MaxDisplayNameLength = 100;

    private ProfilePatch(string? displayName, string? locale)
    {
        DisplayName = displayName;
        Locale = locale;
    }

    public string? DisplayName { get; }

    public string? Locale { get; }

    public static (ProfilePatch? Patch, Dictionary<string, string[]> Errors) Create(string? displayName, string? locale)
    {
        var errors = new Dictionary<string, string[]>();
        displayName = displayName?.Trim();

        if (displayName is null && locale is null)
        {
            errors[string.Empty] = ["Provide at least one profile field."];
        }

        if (displayName is { Length: 0 or > MaxDisplayNameLength })
        {
            errors["displayName"] = [$"Display name must contain 1 to {MaxDisplayNameLength} characters after trimming."];
        }
        else if (displayName?.Contains('\0') == true)
        {
            errors["displayName"] = ["Display name cannot contain a null character."];
        }

        if (locale is not (null or "ar" or "en"))
        {
            errors["locale"] = ["Locale must be ar or en."];
        }

        return (errors.Count == 0 ? new ProfilePatch(displayName, locale) : null, errors);
    }
}
