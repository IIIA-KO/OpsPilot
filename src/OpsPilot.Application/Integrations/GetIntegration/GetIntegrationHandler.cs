using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Application.Integrations.GetIntegration;

public sealed class GetIntegrationHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IIntegrationRepository _repository;

    public GetIntegrationHandler(WorkspaceAuthorization authorization, IIntegrationRepository repository)
    {
        this._authorization = authorization;
        this._repository = repository;
    }

    public async Task<Result<IntegrationDetails>> HandleAsync(
        GetIntegrationQuery query,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(query);

        // The details hold the internal address of a customer system, which members do not need.
        Result access = await this._authorization.AuthorizeAsync(
            query.WorkspaceId,
            WorkspacePermission.ManageIntegrations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        Integration? integration = await this._repository.GetAsync(
            query.WorkspaceId,
            query.IntegrationId,
            cancellationToken
        );

        return integration is null ? IntegrationErrors.NotFound : IntegrationDetails.FromIntegration(integration);
    }
}
