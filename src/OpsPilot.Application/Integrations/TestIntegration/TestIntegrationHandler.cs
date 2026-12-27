using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations.TestIntegration;

public sealed class TestIntegrationHandler
{
    private readonly IntegrationChanges _changes;
    private readonly IIntegrationRepository _repository;
    private readonly IntegrationConnector _connector;
    private readonly IntegrationProviderRegistry _providers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;

    public TestIntegrationHandler(
        IntegrationChanges changes,
        IIntegrationRepository repository,
        IntegrationConnector connector,
        IntegrationProviderRegistry providers,
        IUnitOfWork unitOfWork,
        IntegrationLimits limits,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._repository = repository;
        this._connector = connector;
        this._providers = providers;
        this._unitOfWork = unitOfWork;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<ConnectionTest>> HandleAsync(
        TestIntegrationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._changes.AuthorizeAsync(command.WorkspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        Integration? integration = await this._repository.GetAsync(
            command.WorkspaceId,
            command.IntegrationId,
            cancellationToken
        );
        if (integration is null)
        {
            return IntegrationErrors.NotFound;
        }

        if (integration.Status == IntegrationStatus.Disabled)
        {
            return IntegrationErrors.Disabled;
        }

        long started = this._timeProvider.GetTimestamp();
        Result health = await this.CheckAsync(integration, cancellationToken);
        TimeSpan duration = this._timeProvider.GetElapsedTime(started);
        DateTimeOffset now = this._timeProvider.GetUtcNow();
        Error? failure = health is Error error ? error : null;

        // Busy says nothing about the provider, because no request was sent.
        if (failure != ProviderErrors.Busy)
        {
            integration.RecordTest(failure is null, now);
            // A conflict means that the integration changed during the test. The result is about the old settings then,
            // so the caller gets it, but it is not stored.
            await this._unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new ConnectionTest(now, duration, failure);
    }

    private async Task<Result> CheckAsync(Integration integration, CancellationToken cancellationToken)
    {
        Result<IntegrationConnection> opened = this._connector.Connect(
            integration,
            this._limits.ConnectionTestTimeoutSeconds
        );
        if (opened is Error error)
        {
            return error;
        }

        return this._providers.Get<IIntegrationProvider>(integration.ProviderType) switch
        {
            IIntegrationProvider provider => await provider.CheckHealthAsync(
                (IntegrationConnection)opened.Value!,
                cancellationToken
            ),
            Error missing => missing,
        };
    }
}
