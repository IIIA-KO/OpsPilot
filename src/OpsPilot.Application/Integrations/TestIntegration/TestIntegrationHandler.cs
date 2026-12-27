using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations.TestIntegration;

public sealed class TestIntegrationHandler
{
    private readonly IntegrationChanges _changes;
    private readonly IIntegrationRepository _repository;
    private readonly ICredentialProtector _protector;
    private readonly IntegrationProviderRegistry _providers;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;

    public TestIntegrationHandler(
        IntegrationChanges changes,
        IIntegrationRepository repository,
        ICredentialProtector protector,
        IntegrationProviderRegistry providers,
        IUnitOfWork unitOfWork,
        IntegrationLimits limits,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._repository = repository;
        this._protector = protector;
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
        IntegrationCredentials? credentials = null;
        if (integration.Credentials is { } stored)
        {
            Result<IntegrationCredentials> opened = this._protector.Unprotect(
                new CredentialOwner(integration.WorkspaceId, integration.Id, integration.BaseUrl),
                stored
            );
            if (opened is Error openError)
            {
                return openError;
            }

            credentials = (IntegrationCredentials)opened.Value!;
        }

        Result<IIntegrationProvider> found = this._providers.Get<IIntegrationProvider>(integration.ProviderType);
        if (found is Error missing)
        {
            return missing;
        }

        int timeoutSeconds = Math.Min(integration.Settings.TimeoutSeconds, this._limits.ConnectionTestTimeoutSeconds);
        var connection = new IntegrationConnection(
            integration.Id,
            integration.ProviderType,
            new Uri(integration.BaseUrl, UriKind.Absolute),
            TimeSpan.FromSeconds(timeoutSeconds),
            credentials
        );

        return await ((IIntegrationProvider)found.Value!).CheckHealthAsync(connection, cancellationToken);
    }
}
