using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Infrastructure.Workspaces;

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
            builder.Services.AddSingleton<IWorkspaceMembershipReader>(services =>
                CreateMembershipStore(services.GetRequiredService<IOptions<DevelopmentAuthenticationOptions>>().Value));

            return builder;
        }
    }

    private static InMemoryWorkspaceMembershipStore CreateMembershipStore(DevelopmentAuthenticationOptions options)
    {
        var store = new InMemoryWorkspaceMembershipStore();

        if (options.Enabled)
        {
            foreach (DevelopmentUser user in options.Users)
            {
                foreach (DevelopmentMembership membership in user.Workspaces)
                {
                    if (membership.Role is { } role)
                    {
                        store.Add(membership.WorkspaceId, user.Id, role);
                    }
                }
            }
        }

        return store;
    }
}
