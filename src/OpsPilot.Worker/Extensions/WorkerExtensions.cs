using Microsoft.Extensions.Options;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Evidence;
using OpsPilot.Application.Investigations.ProcessInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Hosting.Integrations;
using OpsPilot.Hosting.Logging;
using OpsPilot.Infrastructure;
using OpsPilot.Worker.Jobs;

namespace OpsPilot.Worker.Extensions;

internal static class WorkerExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureWorker()
        {
            builder.ConfigureLogging();
            builder.AddDefaultHealthChecks();
            builder.AddProviders();
            builder.AddJobProcessing();
            builder.AddAIAnalysis();

            return builder;
        }

        private void AddJobProcessing()
        {
            builder.Services.AddPersistence();
            builder.Services.AddAccountProvisioning();
            builder.Services.AddDemo();
            builder.Services.AddDemoPreparation();
            builder.Services.AddDemoIncidents();
            if (builder.Environment.IsDevelopment())
            {
                // Hosted services start in order, so this one must stay ahead of job processing.
                builder.Services.AddStartupMigration();
            }

            builder.Services
                .AddOptions<JobOptions>()
                .BindConfiguration(JobOptions.SectionName)
                .Validate(
                    options => options.IsValid,
                    $"{JobOptions.SectionName} needs positive limits, times of at most one day, a LeaseDurationSeconds longer than HeartbeatIntervalSeconds and a MaximumRetryDelaySeconds of at least InitialRetryDelaySeconds."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<JobOptions>>().Value);

            builder.Services
                .AddOptions<RetentionOptions>()
                .BindConfiguration(RetentionOptions.SectionName)
                .Validate(
                    options => options.IsValid,
                    $"{RetentionOptions.SectionName} needs FinishedJobsDays, AuditEventsDays and EvidenceDays between 1 and 3650."
                )
                .ValidateOnStart();

            WorkerTimings timings = new();
            builder.Services.AddSingleton(timings);
            builder.Services.Configure<HostOptions>(options =>
            {
                options.ShutdownTimeout = timings.ShutdownTimeout;
                // Otherwise the web server drains first, and job processing hears the stop signal late.
                options.ServicesStopConcurrently = true;
            });

            builder.Services
                .AddOptions<EvidenceOptions>()
                .BindConfiguration(EvidenceOptions.SectionName)
                .Validate(
                    options => options.IsValid,
                    $"{EvidenceOptions.SectionName} has a limit outside its allowed range. See CONFIGURATION.md section 11."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<EvidenceOptions>>().Value);
            builder.Services
                .AddOptions<EvidenceRequestOptions>()
                .BindConfiguration(EvidenceRequestOptions.SectionName)
                .Validate(
                    options => options.IsValid,
                    $"{EvidenceRequestOptions.SectionName} has a limit outside its allowed range. See CONFIGURATION.md section 11."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<EvidenceRequestOptions>>().Value);
            builder.Services.AddScoped<EvidenceCollector>();
            builder.Services.AddScoped<InvestigationContextBuilder>();
            builder.Services.AddScoped<IInvestigationSteps, InvestigationSteps>();
            builder.Services.AddScoped<ProcessInvestigationHandler>();
            builder.Services.AddSingleton<JobRunner>();
            builder.Services.AddSingleton<JobLoopHeartbeat>();

            builder.Services.AddHostedService<MaintenanceService>();
            builder.Services.AddHostedService<JobProcessingService>();
        }
    }
}
