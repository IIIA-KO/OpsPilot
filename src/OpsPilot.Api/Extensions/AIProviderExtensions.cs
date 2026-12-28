using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.ChangeAIProviderConsent;
using OpsPilot.Application.AIProviders.CreateAIProvider;
using OpsPilot.Application.AIProviders.DeleteAIProvider;
using OpsPilot.Application.AIProviders.GetAIProvider;
using OpsPilot.Application.AIProviders.ListAIProviders;
using OpsPilot.Application.AIProviders.TestAIProvider;
using OpsPilot.Application.AIProviders.UpdateAIProvider;
using OpsPilot.Hosting.AI;

namespace OpsPilot.Api.Extensions;

internal static class AIProviderExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureAIProviders()
        {
            builder.AddAIProviders();

            builder.Services.AddScoped<AIProviderValidator>();
            builder.Services.AddScoped<AIProviderChanges>();
            builder.Services.AddScoped<ListAIProvidersHandler>();
            builder.Services.AddScoped<GetAIProviderHandler>();
            builder.Services.AddScoped<CreateAIProviderHandler>();
            builder.Services.AddScoped<UpdateAIProviderHandler>();
            builder.Services.AddScoped<DeleteAIProviderHandler>();
            builder.Services.AddScoped<ChangeAIProviderConsentHandler>();
            builder.Services.AddScoped<TestAIProviderHandler>();

            return builder;
        }
    }
}
