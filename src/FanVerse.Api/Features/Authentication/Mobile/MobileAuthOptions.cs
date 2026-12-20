namespace FanVerse.Api.Features.Authentication.Mobile;

public sealed class MobileAuthOptions
{
    public bool IssuanceEnabled { get; set; }
    public bool ValidationEnabled { get; set; }
    public bool AccountLinksEnabled { get; set; }
    public int LoginAttemptsPerIp { get; set; } = 120;
    public int LoginAttemptsPerAccount { get; set; } = 10;
    public int LoginAttemptsTotal { get; set; } = 600;
}
