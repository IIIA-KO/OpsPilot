using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;
using OpsPilot.Domain.Analysis;

namespace OpsPilot.Application.Analysis.ChangeAISettings;

public sealed class ChangeAISettingsHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IWorkspaceAISettings _settings;
    private readonly IAIProviderRepository _providers;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public ChangeAISettingsHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IWorkspaceAISettings settings,
        IAIProviderRepository providers,
        IAuditWriter audit,
        IUnitOfWork unitOfWork
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._settings = settings;
        this._providers = providers;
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

        if (command is { AnalysisEnabled: null, DefaultProviderId: null, EvidenceRequestsEnabled: null })
        {
            return AnalysisErrors.SettingsRequired;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            if (command.DefaultProviderId is { } providerId
                && await this._providers.GetAsync(command.WorkspaceId, providerId, cancellationToken) is null)
            {
                return AIProviderConnectionErrors.NotFound;
            }

            bool changed = await this.ChangeAsync(command, cancellationToken);
            if (!changed || await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return await this._settings.GetAsync(command.WorkspaceId, cancellationToken);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private async Task<bool> ChangeAsync(ChangeAISettingsCommand command, CancellationToken cancellationToken)
    {
        bool changed = false;
        if (command.AnalysisEnabled is { } enabled
            && await this._settings.SetAnalysisEnabledAsync(command.WorkspaceId, enabled, cancellationToken))
        {
            this.Audit(command.WorkspaceId, enabled ? "Workspace.AIAnalysisEnabled" : "Workspace.AIAnalysisDisabled");
            changed = true;
        }

        if (command.DefaultProviderId is { } providerId
            && await this._settings.SetDefaultProviderAsync(command.WorkspaceId, providerId, cancellationToken))
        {
            this.Audit(
                command.WorkspaceId,
                "Workspace.DefaultAIProviderChanged",
                new Dictionary<string, string> { ["providerId"] = providerId.ToString() }
            );
            changed = true;
        }

        if (command.EvidenceRequestsEnabled is { } allowed
            && await this._settings.SetEvidenceRequestsEnabledAsync(command.WorkspaceId, allowed, cancellationToken))
        {
            this.Audit(command.WorkspaceId, allowed ? "Workspace.AIEvidenceRequestsEnabled" : "Workspace.AIEvidenceRequestsDisabled");
            changed = true;
        }

        return changed;
    }

    private void Audit(Guid workspaceId, string action, IReadOnlyDictionary<string, string>? metadata = null)
    {
        this._audit.Add(new AuditEntry(AuditActorType.User, action, AuditOutcome.Success)
        {
            WorkspaceId = workspaceId,
            ActorUserId = this._currentUser.UserId,
            ResourceType = "Workspace",
            ResourceId = workspaceId,
            Metadata = metadata,
        });
    }
}
