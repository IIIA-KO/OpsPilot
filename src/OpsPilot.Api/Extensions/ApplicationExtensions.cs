using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using OpsPilot.Api.Demo;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.Middleware;
using OpsPilot.Api.OpenApi;
using OpsPilot.Application.Analysis.ChangeAISettings;
using OpsPilot.Application.Analysis.ChooseMainResult;
using OpsPilot.Application.Analysis.GetAISettings;
using OpsPilot.Application.Analysis.GetAnalysis;
using OpsPilot.Application.Analysis.GetAnalysisRequest;
using OpsPilot.Application.Analysis.ListAnalysisRequests;
using OpsPilot.Application.Analysis.ListAnalysisResults;
using OpsPilot.Application.Analysis.ListAnalysisRuns;
using OpsPilot.Application.Analysis.StartAnalysisRun;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Demo;
using OpsPilot.Application.Evidence.GetEvidence;
using OpsPilot.Application.Evidence.ListEvidence;
using OpsPilot.Application.Evidence.ListEvidenceCollections;
using OpsPilot.Application.Evidence.ListEvidenceRequests;
using OpsPilot.Application.Investigations;
using OpsPilot.Application.Investigations.CancelInvestigation;
using OpsPilot.Application.Investigations.CreateInvestigation;
using OpsPilot.Application.Investigations.GetInvestigation;
using OpsPilot.Application.Investigations.ListInvestigations;
using OpsPilot.Application.Investigations.RetryInvestigation;
using OpsPilot.Application.Jobs;
using OpsPilot.Application.RcaDocuments;
using OpsPilot.Application.RcaDocuments.ApproveRcaDocument;
using OpsPilot.Application.RcaDocuments.CreateRcaDocument;
using OpsPilot.Application.RcaDocuments.GetRcaDocument;
using OpsPilot.Application.RcaDocuments.UpdateRcaDocument;
using OpsPilot.Application.Workspaces.ChangeMemberRole;
using OpsPilot.Application.Workspaces.CreateInvitation;
using OpsPilot.Application.Workspaces.GetWorkspace;
using OpsPilot.Application.Workspaces.ListAuditEvents;
using OpsPilot.Application.Workspaces.ListInvitations;
using OpsPilot.Application.Workspaces.ListMembers;
using OpsPilot.Application.Workspaces.RemoveMember;
using OpsPilot.Application.Workspaces.RenameWorkspace;
using OpsPilot.Application.Workspaces.RevokeInvitation;
using OpsPilot.Infrastructure;
using OpsPilot.Integrations.Abstractions;
using Scalar.AspNetCore;
using Serilog;

namespace OpsPilot.Api.Extensions;

internal static class ApplicationExtensions
{
    extension(WebApplicationBuilder builder)
    {
        public WebApplicationBuilder ConfigureBasicServices()
        {
            builder.Services.Configure<KestrelServerOptions>(builder.Configuration.GetSection("Kestrel"));
            builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
            builder.Services.AddApiProblemDetails();
            builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
            builder.Services.AddOpenApi(options =>
            {
                options.AddDocumentTransformer<CookieAuthenticationTransformer>();
                options.AddOperationTransformer<CookieAuthenticationTransformer>();
                // Every endpoint nests its own Request, and the default name would merge them into one schema.
                options.CreateSchemaReferenceId = type =>
                    OpenApiOptions.CreateDefaultSchemaReferenceId(type) is { } name && type.Type.DeclaringType is { } endpoint
                        ? $"{endpoint.Name}{name}"
                        : OpenApiOptions.CreateDefaultSchemaReferenceId(type);
            });

            // Over HTTPS as well: only the public files of the site are compressed, never an answer with private data.
            builder.Services.AddResponseCompression(options => options.EnableForHttps = true);

            builder.AddDefaultHealthChecks();

            return builder;
        }

        public WebApplicationBuilder ConfigureInvestigations()
        {
            builder.Services
                .AddOptions<InvestigationOptions>()
                .BindConfiguration(InvestigationOptions.SectionName)
                .Validate(
                    options => options.MaximumTimeRangeHours > 0
                        && options.MaximumSearchLength > 0
                        && options.MaximumPage > 0
                        && options.DefaultPageSize >= 1
                        && options.DefaultPageSize <= options.MaximumPageSize,
                    $"{InvestigationOptions.SectionName} needs positive limits (MaximumTimeRangeHours, MaximumSearchLength, MaximumPage) and a DefaultPageSize between 1 and MaximumPageSize."
                )
                .Validate<IntegrationLimits>(
                    (options, limits) => options.MaximumTimeRangeHours <= limits.MaximumQueryRangeHours,
                    $"{InvestigationOptions.SectionName}:MaximumTimeRangeHours must not be larger than {IntegrationLimits.SectionName}:MaximumQueryRangeHours, or no evidence could be collected."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services =>
                services.GetRequiredService<IOptions<InvestigationOptions>>().Value);

            builder.Services.AddPersistence();
            if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddStartupMigration();
            }

            builder.Services
                .AddOptions<JobOptions>()
                .BindConfiguration(JobOptions.SectionName)
                .Validate(
                    options => options.IsValid,
                    $"{JobOptions.SectionName} needs positive limits, times of at most one day, a LeaseDurationSeconds above HeartbeatIntervalSeconds and a MaximumRetryDelaySeconds of at least InitialRetryDelaySeconds."
                )
                .ValidateOnStart();
            builder.Services.AddSingleton(services => services.GetRequiredService<IOptions<JobOptions>>().Value);

            builder.Services.AddScoped<WorkspaceAuthorization>();
            builder.Services.AddScoped<CreateInvestigationHandler>();
            builder.Services.AddScoped<GetInvestigationHandler>();
            builder.Services.AddScoped<ListInvestigationsHandler>();
            builder.Services.AddScoped<CancelInvestigationHandler>();
            builder.Services.AddScoped<RetryInvestigationHandler>();
            builder.Services.AddScoped<GetAnalysisHandler>();
            builder.Services.AddScoped<ListAnalysisRequestsHandler>();
            builder.Services.AddScoped<ListEvidenceRequestsHandler>();
            builder.Services.AddScoped<ListEvidenceHandler>();
            builder.Services.AddScoped<GetEvidenceHandler>();
            builder.Services.AddScoped<ListEvidenceCollectionsHandler>();
            builder.Services.AddScoped<RcaDocumentAccess>();
            builder.Services.AddScoped<GetRcaDocumentHandler>();
            builder.Services.AddScoped<CreateRcaDocumentHandler>();
            builder.Services.AddScoped<UpdateRcaDocumentHandler>();
            builder.Services.AddScoped<ApproveRcaDocumentHandler>();
            builder.Services.AddScoped<GetAnalysisRequestHandler>();
            builder.Services.AddScoped<GetAISettingsHandler>();
            builder.Services.AddScoped<ChangeAISettingsHandler>();
            builder.Services.AddScoped<StartAnalysisRunHandler>();
            builder.Services.AddScoped<ListAnalysisRunsHandler>();
            builder.Services.AddScoped<ListAnalysisResultsHandler>();
            builder.Services.AddScoped<ChooseMainResultHandler>();
            builder.Services.AddScoped<ChangeMemberRoleHandler>();
            builder.Services.AddScoped<CreateInvitationHandler>();
            builder.Services.AddScoped<GetWorkspaceHandler>();
            builder.Services.AddScoped<ListAuditEventsHandler>();
            builder.Services.AddScoped<ListInvitationsHandler>();
            builder.Services.AddScoped<ListMembersHandler>();
            builder.Services.AddScoped<RemoveMemberHandler>();
            builder.Services.AddScoped<RenameWorkspaceHandler>();
            builder.Services.AddScoped<RevokeInvitationHandler>();

            builder.Services.AddDemo();
            builder.Services.AddDemoIncidents();
            builder.Services.AddScoped<DemoAccess>();
            builder.Services.AddScoped<DemoRunInvestigations>();
            builder.Services.AddScoped<GetDemoHandler>();
            builder.Services.AddScoped<StartDemoIncidentHandler>();
            builder.Services.AddScoped<InvestigateDemoRunHandler>();

            builder.Services.AddEndpoints(typeof(ApplicationExtensions).Assembly);

            return builder;
        }
    }

    extension(WebApplication app)
    {
        public void ConfigureMiddleware()
        {
            // First, so that everything after it sees the client's scheme and address.
            app.UseForwardedHeaders();
            app.UseSecurityHeaders();
            app.UseExceptionHandler();
            app.UseStatusCodePages();
            app.UseSerilogRequestLogging();

            if (!app.Environment.IsDevelopment())
            {
                app.UseHsts();
                app.UseRequireHttps();
            }

            app.UseWebApp();
            // Before authentication, so that a refused request does no work at all. Every limit of a demo counts addresses.
            bool isDemo = app.Services.GetRequiredService<DemoOptions>().Enabled;
            if (isDemo)
            {
                app.UseRateLimiter();
                app.UseMiddleware<DemoWriteGateMiddleware>();
            }

            app.UseAuthentication();
            app.UseAuthorization();
            app.UseMiddleware<AntiforgeryValidationMiddleware>();
            if (!isDemo)
            {
                app.UseRateLimiter();
            }

            if (app.Environment.IsDevelopment())
            {
                app.MapOpenApi();
                app.MapScalarApiReference();
            }

            app.MapDefaultEndpoints();
            app.MapEndpoints(app.MapGroup("api/v1").RequireAuthorization());
        }
    }
}
