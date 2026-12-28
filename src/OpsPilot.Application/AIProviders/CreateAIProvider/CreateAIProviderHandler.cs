using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.CreateAIProvider;

public sealed class CreateAIProviderHandler
{
    private readonly AIProviderChanges _changes;
    private readonly AIProviderValidator _validator;
    private readonly AIProviderConnector _connector;
    private readonly IAIProviderRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AILimits _limits;
    private readonly TimeProvider _timeProvider;

    public CreateAIProviderHandler(
        AIProviderChanges changes,
        AIProviderValidator validator,
        AIProviderConnector connector,
        IAIProviderRepository repository,
        IUnitOfWork unitOfWork,
        AILimits limits,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._validator = validator;
        this._connector = connector;
        this._repository = repository;
        this._unitOfWork = unitOfWork;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<AIProviderDetails>> HandleAsync(
        CreateAIProviderCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._changes.AuthorizeAsync(command.WorkspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        Result<AIProviderConnection> created = this.Create(command);
        if (created is not AIProviderConnection provider)
        {
            return (Error)created.Value!;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            IReadOnlyList<AIProviderConnection> existing =
                await this._repository.ListAsync(command.WorkspaceId, cancellationToken);
            if (existing.Any(x => x.Name == provider.Name))
            {
                return AIProviderConnectionErrors.NameTaken;
            }

            if (existing.Count >= this._limits.MaximumProvidersPerWorkspace)
            {
                return AIProviderConnectionErrors.LimitReached(this._limits.MaximumProvidersPerWorkspace);
            }

            this._repository.Add(provider);
            this._changes.Audit(provider, "AIProvider.Created");
            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return AIProviderDetails.FromProvider(provider);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private Result<AIProviderConnection> Create(CreateAIProviderCommand command)
    {
        if (command.Kind is not { } kind)
        {
            return new ValidationError([AIProviderConnectionErrors.InvalidKind]);
        }

        Result<ValidAIProvider> validated = this._validator.Validate(kind, command.Input);
        if (validated is not ValidAIProvider valid)
        {
            return (Error)validated.Value!;
        }

        if (kind == AIProviderKind.Anthropic && command.Input.ApiKey is null)
        {
            return new ValidationError([AIProviderConnectionErrors.ApiKeyRequired]);
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        Result<AIProviderConnection> created = AIProviderConnection.Create(
            command.WorkspaceId,
            command.Input.Name,
            kind,
            valid.Endpoint,
            command.Input.Model,
            valid.Limits,
            now
        );
        if (created is not AIProviderConnection provider || command.Input.ApiKey is not { } apiKey)
        {
            return created;
        }

        Result<ProtectedCredentials> secret = this._connector.ProtectApiKey(provider, valid.Endpoint, apiKey);
        if (secret is not ProtectedCredentials encrypted)
        {
            return (Error)secret.Value!;
        }

        provider.SetApiKey(encrypted, now);

        return provider;
    }
}
