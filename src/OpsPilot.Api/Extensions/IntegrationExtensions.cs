using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.ChangeAvailability;
using OpsPilot.Application.Integrations.CreateIntegration;
using OpsPilot.Application.Integrations.DeleteIntegration;
using OpsPilot.Application.Integrations.GetIntegration;
using OpsPilot.Application.Integrations.ListIntegrations;
using OpsPilot.Application.Integrations.ReplaceCredentials;
using OpsPilot.Application.Integrations.TestIntegration;
using OpsPilot.Application.Integrations.UpdateIntegration;
using OpsPilot.Hosting.Integrations;

namespace OpsPilot.Api.Extensions;

internal static class IntegrationExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureIntegrations()
        {
            builder.AddProviders();

            builder.Services.AddScoped<IntegrationValidator>();
            builder.Services.AddScoped<IntegrationChanges>();
            builder.Services.AddScoped<ListIntegrationsHandler>();
            builder.Services.AddScoped<GetIntegrationHandler>();
            builder.Services.AddScoped<CreateIntegrationHandler>();
            builder.Services.AddScoped<UpdateIntegrationHandler>();
            builder.Services.AddScoped<ReplaceCredentialsHandler>();
            builder.Services.AddScoped<ChangeAvailabilityHandler>();
            builder.Services.AddScoped<DeleteIntegrationHandler>();
            builder.Services.AddScoped<TestIntegrationHandler>();

            return builder;
        }
    }
}
