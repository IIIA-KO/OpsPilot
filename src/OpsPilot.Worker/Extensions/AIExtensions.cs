using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Jobs;
using OpsPilot.Hosting.AI;

namespace OpsPilot.Worker.Extensions;

internal static class AIExtensions
{
    private const string RemovedSection = "AiProvider";

    extension(WebApplicationBuilder builder)
    {
        public void AddAIAnalysis()
        {
            builder.AddAIProviders();
            builder.Services
                .AddOptions<AILimits>()
                .Validate<JobOptions>(
                    (limits, jobs) => 2 * limits.MaximumTimeoutSeconds <= jobs.AnalysisTimeLimitSeconds,
                    $"{JobOptions.SectionName}:AnalysisTimeLimitSeconds must be at least twice {AILimits.SectionName}:MaximumTimeoutSeconds: an analysis may need a second call."
                )
                // Ignoring them would silently stop the analysis that the operator set up with them.
                .Validate<IConfiguration>(
                    (_, configuration) => configuration.GetSection(RemovedSection).AsEnumerable()
                        .All(x => string.IsNullOrWhiteSpace(x.Value)),
                    $"The {RemovedSection} settings are no longer used: each workspace has its own AI providers and keys. Remove every {RemovedSection} setting, then add the provider in the workspace. See CONFIGURATION.md section 9."
                );
            builder.Services.AddScoped<AnalysisCalls>();
            builder.Services.AddScoped<EvidenceRequester>();
            builder.Services.AddScoped<InvestigationAnalyzer>();
        }
    }
}
