using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;

namespace OpsPilot.Application.Analysis.GetAISettings;

public sealed class GetAISettingsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly IWorkspaceAISettings _settings;

    public GetAISettingsHandler(
        WorkspaceAuthorization authorization,
        IWorkspaceAISettings settings
    )
    {
        this._authorization = authorization;
        this._settings = settings;
    }

    public async Task<Result<AISettings>> HandleAsync(GetAISettingsQuery query, CancellationToken cancellationToken)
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

        return new AISettings(await this._settings.IsAnalysisEnabledAsync(query.WorkspaceId, cancellationToken));
    }
}
