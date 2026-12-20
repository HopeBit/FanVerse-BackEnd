using FanVerse.Api.Features.Authentication.Mobile.Sessions;
using FanVerse.Api.Features.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using OpenIddict.Validation.AspNetCore;

namespace FanVerse.Api.OpenApi;

public static class FanVerseOpenApiExtensions
{
    public static IServiceCollection AddFanVerseOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    Description = "FanVerse OpenIddict access token or an enabled first-party mobile access token."
                };
                return Task.CompletedTask;
            });

            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                if (!metadata.OfType<IAllowAnonymous>().Any() &&
                    metadata.OfType<IAuthorizeData>().Any(policy =>
                        policy.AuthenticationSchemes == OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme ||
                        policy.AuthenticationSchemes == MobileSessionAuthentication.SchemeName ||
                        policy.Policy == MobileSessionAuthentication.ProfilePolicy))
                {
                    operation.Security ??= [];
                    operation.Security.Add(new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
                    });
                }

                return Task.CompletedTask;
            });

            options.AddSchemaTransformer((schema, context, _) =>
            {
                if (context.JsonTypeInfo.Type == typeof(UpdateMeRequest) && schema.Properties is { } fields)
                {
                    schema.AdditionalPropertiesAllowed = false;
                    schema.MinProperties = 1;
                    foreach (var field in fields.Values.OfType<OpenApiSchema>())
                    {
                        field.Type = JsonSchemaType.String;
                    }
                }

                return Task.CompletedTask;
            });
        });
}
