using Asp.Versioning;

namespace FanVerse.Api.Versioning;

public static class ApiVersioningServiceCollectionExtensions
{
    public static IServiceCollection AddFanVerseApiVersioning(
        this IServiceCollection services)
    {
        services.AddApiVersioning(options =>
        {
            options.ApiVersionReader = new UrlSegmentApiVersionReader();
            options.ReportApiVersions = true;
        }).AddMvc();

        return services;
    }
}