using System.Globalization;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Domain;
using OpsPilot.Domain.Analysis;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Analysis.ChooseMainResult;

public sealed class ChooseMainResultHandler
{
    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _investigations;
    private readonly IAnalysisRepository _analyses;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;

    public ChooseMainResultHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository investigations,
        IAnalysisRepository analyses,
        IAuditWriter audit,
        IUnitOfWork unitOfWork
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._investigations = investigations;
        this._analyses = analyses;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
    }

    public async Task<Result<AnalysisDetails>> HandleAsync(
        ChooseMainResultCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._authorization.AuthorizeAsync(
            command.WorkspaceId,
            WorkspacePermission.CreateInvestigations,
            cancellationToken
        );
        if (access is Error accessError)
        {
            return accessError;
        }

        if (command.Version is not { } version)
        {
            return AnalysisErrors.VersionRequired;
        }

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            Investigation? investigation = await this._investigations.GetAsync(
                command.WorkspaceId,
                command.InvestigationId,
                cancellationToken
            );
            if (investigation is null)
            {
                return InvestigationErrors.NotFound;
            }

            InvestigationResult? result = await this._analyses.GetResultAsync(
                command.WorkspaceId,
                command.InvestigationId,
                version,
                cancellationToken
            );
            if (result is null)
            {
                return AnalysisErrors.ResultNotFound;
            }

            if (investigation.ChooseMainResult(version))
            {
                this.Audit(investigation, version);
            }

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return AnalysisDetails.FromResult(result);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private void Audit(Investigation investigation, int version)
    {
        this._audit.Add(new AuditEntry(AuditActorType.User, "Investigation.MainResultChosen", AuditOutcome.Success)
        {
            WorkspaceId = investigation.WorkspaceId,
            ActorUserId = this._currentUser.UserId,
            ResourceType = "Investigation",
            ResourceId = investigation.Id,
            Metadata = new Dictionary<string, string> { ["version"] = version.ToString(CultureInfo.InvariantCulture) },
        });
    }
}
