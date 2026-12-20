namespace FanVerse.Api.Features.Authentication.Registration;

internal sealed class RegistrationOptions
{
    public const int DefaultRequestsPerIpPerMinute = 600;

    public bool Enabled { get; set; }
    public int RequestsPerIpPerMinute { get; set; } = DefaultRequestsPerIpPerMinute;
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public string SmtpUsername { get; set; } = "";
    public string SmtpPassword { get; set; } = "";
    public string FromAddress { get; set; } = "";
}
