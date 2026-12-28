using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis.ChangeAISettings;

public sealed class ChangeAISettingsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceAISettings _settings;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public ChangeAISettingsHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceAISettings settings,
        IAuditWriter audit,
        IUnitOfWork unitOfWork
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._settings = settings;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
    }

    public async Task<Result<AISettings>> HandleAsync(ChangeAISettingsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.ManageAISettings,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (command.AnalysisEnabled is not { } enabled)
        {
            return AnalysisErrors.EnabledRequired;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            if (!await this._settings.SetAnalysisEnabledAsync(command.WorkspaceId, enabled, cancellationToken))
            {
                return new AISettings(enabled);
            }

            string action = enabled ? "Workspace.AIAnalysisEnabled" : "Workspace.AIAnalysisDisabled";
            this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
            {
                WorkspaceId = command.WorkspaceId,
                ActorUserId = this._currentUser.UserId,
                ResourceType = "Workspace",
                ResourceId = command.WorkspaceId,
            });
            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return new AISettings(enabled);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }
}
