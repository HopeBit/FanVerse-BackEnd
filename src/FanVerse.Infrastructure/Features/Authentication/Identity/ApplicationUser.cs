using Microsoft.AspNetCore.Identity;

namespace FanVerse.Infrastructure.Features.Authentication.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public string? DisplayName { get; set; }

    public string? Locale { get; set; }
}
