using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.ListIntegrations;

public sealed class ListIntegrationsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IIntegrationRepository _repository;

    public ListIntegrationsHandler(WorkspaceAuthorization authorization, IIntegrationRepository repository)
    {
        this._authorization = authorization;
        this._repository = repository;
    }

    public async Task<Result<IntegrationDetails[]>> HandleAsync(
        ListIntegrationsQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        Result access = await this._authorization.AuthorizeAsync(
            query.WorkspaceId,
            WorkspacePermission.ViewIntegrations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        IReadOnlyList<Integration> integrations = await this._repository.ListAsync(query.WorkspaceId, cancellationToken);

        return integrations.Select(IntegrationDetails.FromIntegration).ToArray();
    }
}
