using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Integrations.Abstractions;

namespace OpsPilot.Application.Integrations.CreateIntegration;

public sealed class CreateIntegrationHandler
{
    private readonly IntegrationChanges _changes;
    private readonly IntegrationValidator _validator;
    private readonly IIntegrationRepository _repository;
    private readonly ICredentialProtector _protector;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IntegrationLimits _limits;
    private readonly TimeProvider _timeProvider;

    public CreateIntegrationHandler(
        IntegrationChanges changes,
        IntegrationValidator validator,
        IIntegrationRepository repository,
        ICredentialProtector protector,
        IUnitOfWork unitOfWork,
        IntegrationLimits limits,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._validator = validator;
        this._repository = repository;
        this._protector = protector;
        this._unitOfWork = unitOfWork;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<IntegrationDetails>> HandleAsync(
        CreateIntegrationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._changes.AuthorizeAsync(command.WorkspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        Result<Integration> created = this.Create(command);
        if (created is not Integration integration)
        {
            return (Error)created.Value!;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            IReadOnlyList<Integration> existing = await this._repository.ListAsync(command.WorkspaceId, cancellationToken);
            if (existing.Any(x => x.Name == integration.Name))
            {
                return IntegrationErrors.NameTaken;
            }

            if (existing.Count >= this._limits.MaximumPerWorkspace)
            {
                return IntegrationErrors.LimitReached(this._limits.MaximumPerWorkspace);
            }

            this._repository.Add(integration);
            this._changes.Audit(integration, "Integration.Created");
            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return IntegrationDetails.FromIntegration(integration);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private Result<Integration> Create(CreateIntegrationCommand command)
    {
        Result<ValidConfiguration> validated = this._validator.Validate(
            command.Name,
            command.Configuration,
            command.Credentials
        );
        if (command.ProviderType is not { } providerType)
        {
            return validated is ValidationError others
                ? new ValidationError([IntegrationErrors.InvalidProvider, .. others.Errors])
                : new ValidationError([IntegrationErrors.InvalidProvider]);
        }

        if (validated is not ValidConfiguration configuration)
        {
            return (Error)validated.Value!;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        Result<Integration> created = Integration.Create(
            command.WorkspaceId,
            command.Name,
            providerType,
            configuration.Endpoint,
            configuration.Settings,
            now
        );
        if (created is not Integration integration || command.Credentials is null or { IsNone: true })
        {
            return created;
        }

        Result<ProtectedCredentials> credentials = command.Credentials.Protect(
            this._protector,
            new CredentialOwner(integration.WorkspaceId, integration.Id, integration.BaseUrl)
        );
        if (credentials is not ProtectedCredentials secret)
        {
            return (Error)credentials.Value!;
        }

        integration.ReplaceCredentials(secret, now);

        return integration;
    }
}
