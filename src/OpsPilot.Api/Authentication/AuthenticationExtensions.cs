using Microsoft.AspNetCore.Authentication;
using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Authentication;

internal static class AuthenticationExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureAuthentication()
        {
            builder.Services
                .AddOptions<DevelopmentAuthenticationOptions>()
                .BindConfiguration(DevelopmentAuthenticationOptions.SectionName)
                .Validate<IHostEnvironment>(
                    (options, environment) => !options.Enabled || environment.IsDevelopment(),
                    $"{DevelopmentAuthenticationOptions.SectionName}:Enabled must be false outside the Development environment."
                )
                .Validate(
                    options => !options.Enabled || options.HasValidRoles,
                    $"{DevelopmentAuthenticationOptions.SectionName}:Users needs a Role of Owner, Admin, Member or Viewer for every workspace."
                )
                .ValidateOnStart();

            builder.Services
                .AddAuthentication(DevelopmentAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, DevelopmentAuthenticationHandler>(
                    DevelopmentAuthenticationHandler.SchemeName,
                    null
                );
            builder.Services.AddAuthorization();

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddHostedService<DevelopmentDataSeedingService>();

            return builder;
        }
    }
}
