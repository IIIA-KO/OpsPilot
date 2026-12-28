using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.AIProviders.ListAIProviders;

public sealed record AIProviderList(IReadOnlyList<AIProviderDetails> Items);

public sealed class ListAIProvidersHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IAIProviderRepository _repository;

    public ListAIProvidersHandler(WorkspaceAuthorization authorization, IAIProviderRepository repository)
    {
        this._authorization = authorization;
        this._repository = repository;
    }

    public async Task<Result<AIProviderList>> HandleAsync(ListAIProvidersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        Result access = await this._authorization.AuthorizeAsync(
            query.WorkspaceId,
            WorkspacePermission.ViewInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        return new AIProviderList([
            .. (await this._repository.ListAsync(query.WorkspaceId, cancellationToken)).Select(AIProviderDetails.FromProvider),
        ]);
    }
}
