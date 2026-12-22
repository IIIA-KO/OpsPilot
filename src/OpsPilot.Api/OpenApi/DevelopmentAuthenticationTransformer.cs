using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using OpsPilot.Api.Authentication;

namespace OpsPilot.Api.OpenApi;

internal sealed class DevelopmentAuthenticationTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(document);

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[DevelopmentAuthenticationHandler.SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            In = ParameterLocation.Header,
            Name = DevelopmentAuthenticationHandler.UserHeader,
            Description = "Development only: the ID of a user configured under Authentication:Development:Users.",
        };

        document.Security ??= [];
        document.Security.Add(
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(DevelopmentAuthenticationHandler.SchemeName, document)] = [],
            }
        );

        return Task.CompletedTask;
    }
}
