using Microsoft.Extensions.Options;
using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.ChangeAIProviderConsent;
using OpsPilot.Application.AIProviders.CreateAIProvider;
using OpsPilot.Application.AIProviders.DeleteAIProvider;
using OpsPilot.Application.Analysis;
using OpsPilot.Application.Analysis.ChangeAISettings;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Demo;
using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.CreateIntegration;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Worker.Commands;

internal static class DemoCommands
{
    // The handlers check the permissions of the user they act for, and a command acts for the demo's Owner.
    private sealed record OperatorUser(Guid UserId) : ICurrentUser;

    public static async Task<Result> PrepareAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        DemoOptions options = services.GetRequiredService<IOptions<DemoOptions>>().Value;
        if (!options.Enabled)
        {
            return DisabledError;
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        IServiceProvider provider = scope.ServiceProvider;

        return await provider.GetRequiredService<IDemoStore>().ExclusivelyAsync<Result>(
            async () =>
            {
                Result<DemoWorkspaceOwner> ensured = await provider.GetRequiredService<IDemoAccounts>()
                    .EnsureAsync(cancellationToken);

                return ensured switch
                {
                    DemoWorkspaceOwner owner => await FillAsync(provider, options, owner, cancellationToken),
                    Error error => error,
                };
            },
            result => result is { Value: Success },
            cancellationToken
        );
    }

    public static async Task<Result<string>> RecordAsync(
        IServiceProvider services,
        string incidentId,
        CancellationToken cancellationToken
    )
    {
        if (!services.GetRequiredService<IOptions<DemoOptions>>().Value.IsLive)
        {
            return DemoErrors.NotLive;
        }

        Result<DemoState> read = await services.GetRequiredService<IDemoIncidents>().GetStateAsync(cancellationToken);
        if (read is not DemoState state)
        {
            return (Error)read.Value!;
        }

        if (state.Incidents.FirstOrDefault(x => x.Id == incidentId) is not { } incident)
        {
            return DemoErrors.IncidentNotFound;
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<IDemoRecordingStore>()
            .ExportAsync(incident, cancellationToken);
    }

    public static async Task<Result> SetAIAsync(
        IServiceProvider services,
        AIProviderKind kind,
        string model,
        string? baseUrl,
        string apiKey,
        CancellationToken cancellationToken
    )
    {
        DemoOptions options = services.GetRequiredService<IOptions<DemoOptions>>().Value;
        if (!options.IsLive)
        {
            return options.Enabled ? DemoErrors.NoAIWithRecordings : DisabledError;
        }

        await using AsyncServiceScope scope = services.CreateAsyncScope();
        IServiceProvider provider = scope.ServiceProvider;
        IDemoStore store = provider.GetRequiredService<IDemoStore>();

        return await store.ExclusivelyAsync<Result>(
            async () => await store.FindOperatorAsync(cancellationToken) is { } owner
                ? await ReplaceProviderAsync(
                    provider,
                    owner,
                    kind,
                    new AIProviderInput
                    {
                        Name = DemoIdentity.AIProvider,
                        Model = model,
                        BaseUrl = baseUrl,
                        ApiKey = apiKey.Length == 0 ? null : apiKey,
                    },
                    cancellationToken
                )
                : DemoErrors.NotPrepared,
            result => result is { Value: Success },
            cancellationToken
        );
    }

    private static Error DisabledError =>
        Error.Conflict("Demo.Disabled", "Demo:Enabled is false. This command is only for a demo installation.");

    private static async Task<Result> FillAsync(
        IServiceProvider services,
        DemoOptions options,
        DemoWorkspaceOwner owner,
        CancellationToken cancellationToken
    )
    {
        Result added = await AddIntegrationsAsync(services, options, owner, cancellationToken);
        if (added is Error || !options.IsRecorded)
        {
            return added;
        }

        Result<int> imported = await services.GetRequiredService<IDemoRecordingStore>().ImportAsync(cancellationToken);

        return imported.Value is Error error ? error : new Success();
    }

    private static async Task<Result> AddIntegrationsAsync(
        IServiceProvider services,
        DemoOptions options,
        DemoWorkspaceOwner owner,
        CancellationToken cancellationToken
    )
    {
        var user = new OperatorUser(owner.UserId);
        var authorization = new WorkspaceAuthorization(
            user,
            services.GetRequiredService<IWorkspaceMembershipReader>()
        );
        IIntegrationRepository repository = services.GetRequiredService<IIntegrationRepository>();
        IUnitOfWork unitOfWork = services.GetRequiredService<IUnitOfWork>();
        IntegrationLimits limits = services.GetRequiredService<IntegrationLimits>();
        var create = new CreateIntegrationHandler(
            new IntegrationChanges(
                authorization,
                user,
                repository,
                services.GetRequiredService<IAuditWriter>(),
                unitOfWork
            ),
            new IntegrationValidator(services.GetRequiredService<IEndpointPolicy>(), limits),
            repository,
            services.GetRequiredService<ICredentialProtector>(),
            unitOfWork,
            limits,
            services.GetRequiredService<TimeProvider>()
        );

        IReadOnlyList<Integration> existing = await repository.ListAsync(owner.WorkspaceId, cancellationToken);
        (string Name, IntegrationProviderType Type, string Url)[] wanted =
        [
            (DemoIdentity.PrometheusIntegration, IntegrationProviderType.Prometheus, options.PrometheusUrl),
            (DemoIdentity.LokiIntegration, IntegrationProviderType.Loki, options.LokiUrl),
        ];
        foreach ((string name, IntegrationProviderType type, string url) in wanted)
        {
            if (existing.Any(x => x.Name == name))
            {
                continue;
            }

            var command = new CreateIntegrationCommand(
                owner.WorkspaceId,
                name,
                type,
                new ConfigurationInput(url, null, null),
                null
            );
            Result<IntegrationDetails> created = await create.HandleAsync(command, cancellationToken);
            if (created is Error error)
            {
                return error;
            }
        }

        return new Success();
    }

    private static async Task<Result> ReplaceProviderAsync(
        IServiceProvider services,
        DemoWorkspaceOwner owner,
        AIProviderKind kind,
        AIProviderInput input,
        CancellationToken cancellationToken
    )
    {
        var user = new OperatorUser(owner.UserId);
        var authorization = new WorkspaceAuthorization(
            user,
            services.GetRequiredService<IWorkspaceMembershipReader>()
        );
        IAIProviderRepository repository = services.GetRequiredService<IAIProviderRepository>();
        IWorkspaceAISettings settings = services.GetRequiredService<IWorkspaceAISettings>();
        IAuditWriter audit = services.GetRequiredService<IAuditWriter>();
        IUnitOfWork unitOfWork = services.GetRequiredService<IUnitOfWork>();
        TimeProvider timeProvider = services.GetRequiredService<TimeProvider>();
        AILimits limits = services.GetRequiredService<AILimits>();
        var changes = new AIProviderChanges(authorization, user, repository, audit, unitOfWork);

        // Removed and created again, because an update can neither change the type nor remove a key.
        var delete = new DeleteAIProviderHandler(changes, settings, timeProvider);
        foreach (AIProviderConnection old in await repository.ListAsync(owner.WorkspaceId, cancellationToken))
        {
            Result<AIProviderDetails> deleted = await delete.HandleAsync(
                new DeleteAIProviderCommand(owner.WorkspaceId, old.Id),
                cancellationToken
            );
            if (deleted is Error deleteError)
            {
                return deleteError;
            }
        }

        var create = new CreateAIProviderHandler(
            changes,
            new AIProviderValidator(services.GetRequiredService<IAIEndpointPolicy>(), limits),
            services.GetRequiredService<AIProviderConnector>(),
            repository,
            unitOfWork,
            limits,
            timeProvider
        );
        Result<AIProviderDetails> created = await create.HandleAsync(
            new CreateAIProviderCommand(owner.WorkspaceId, kind, input),
            cancellationToken
        );
        if (created is not AIProviderDetails added)
        {
            return (Error)created.Value!;
        }

        Result<AIProviderDetails> consented = await new ChangeAIProviderConsentHandler(changes, user, timeProvider)
            .HandleAsync(
                new ChangeAIProviderConsentCommand(owner.WorkspaceId, added.Id, true, added.BaseUrl),
                cancellationToken
            );
        if (consented is Error consentError)
        {
            return consentError;
        }

        var enable = new ChangeAISettingsHandler(authorization, user, settings, repository, audit, unitOfWork);
        Result<AISettings> enabled = await enable.HandleAsync(
            new ChangeAISettingsCommand(owner.WorkspaceId, true, added.Id),
            cancellationToken
        );

        return enabled.Value is Error settingsError ? settingsError : new Success();
    }
}
