using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.AI.Anthropic;
using OpsPilot.AI.OpenAICompatible;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Jobs;
using OpsPilot.Infrastructure;

namespace OpsPilot.Worker.Extensions;

internal static class AIExtensions
{
    private const string Section = AIProviderOptions.SectionName;

    extension(WebApplicationBuilder builder)
    {
        public void AddAIAnalysis()
        {
            builder.Services
                .AddOptions<AIProviderOptions>()
                .BindConfiguration(Section)
                .Validate(
                    options => !options.IsIncomplete,
                    $"{Section}:Provider is missing, but other {Section} settings are present. Set it, or remove them to run without AI."
                )
                .Validate(
                    options => !options.IsConfigured || IsKnown(options.Provider),
                    $"{Section}:Provider must be {OpenAICompatibleProvider.ProviderName} or {AnthropicProvider.ProviderName}."
                )
                .Validate(
                    options => !options.IsConfigured || !string.IsNullOrWhiteSpace(options.Model),
                    $"{Section}:Model is required."
                )
                .Validate(
                    options => string.IsNullOrWhiteSpace(options.BaseUrl) || options.BaseUri is not null,
                    $"{Section}:BaseUrl must be an http or https address without credentials, query or fragment."
                )
                .Validate(
                    options => options.Provider != OpenAICompatibleProvider.ProviderName || options.BaseUri is not null,
                    $"{Section}:BaseUrl is required for {OpenAICompatibleProvider.ProviderName}."
                )
                .Validate(
                    options => options.Provider != AnthropicProvider.ProviderName || !string.IsNullOrWhiteSpace(options.ApiKey),
                    $"{Section}:ApiKey is required for {AnthropicProvider.ProviderName}."
                )
                .Validate(
                    options => options.HasValidApiKey,
                    $"{Section}:ApiKey must not contain spaces or control characters."
                )
                .Validate(
                    options => options.HasValidLimits,
                    $"{Section} has a limit outside its allowed range. See CONFIGURATION.md section 9."
                )
                .Validate<JobOptions>(
                    (options, jobs) => !options.IsConfigured || 2 * options.TimeoutSeconds <= jobs.AnalysisTimeLimitSeconds,
                    $"{JobOptions.SectionName}:AnalysisTimeLimitSeconds must be at least twice {Section}:TimeoutSeconds: an analysis may need a second call."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<AIProviderOptions>>().Value);
            builder.Services.AddSingleton<AnalysisSlots>();
            builder.Services.AddScoped<InvestigationAnalyzer>();

            // Without a provider none is registered. A wrong name stops the start through the validation above.
            if (IsKnown(builder.Configuration[$"{Section}:{nameof(AIProviderOptions.Provider)}"]))
            {
                builder.Services.AddAIAccess(Create);
            }
        }
    }

    private static bool IsKnown(string? provider) =>
        provider is OpenAICompatibleProvider.ProviderName or AnthropicProvider.ProviderName;

    private static IAIProvider Create(IAIHttpClient client, AIProviderOptions options) =>
        options.Provider == AnthropicProvider.ProviderName
            ? new AnthropicProvider(client, options)
            : new OpenAICompatibleProvider(client, options);
}
