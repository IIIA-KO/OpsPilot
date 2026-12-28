using OpsPilot.Application.Abstractions;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.GetAIProvider;

public sealed class GetAIProviderHandler
{
    private readonly AIProviderChanges _changes;
    private readonly IAIProviderRepository _repository;

    public GetAIProviderHandler(AIProviderChanges changes, IAIProviderRepository repository)
    {
        this._changes = changes;
        this._repository = repository;
    }

    public async Task<Result<AIProviderDetails>> HandleAsync(GetAIProviderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        Result access = await this._changes.AuthorizeAsync(query.WorkspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        return await this._repository.GetAsync(query.WorkspaceId, query.ProviderId, cancellationToken) is { } provider
            ? AIProviderDetails.FromProvider(provider)
            : AIProviderConnectionErrors.NotFound;
    }
}
