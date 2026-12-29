using System.Security.Cryptography;
using System.Text.Json;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Authorization;
using OpsPilot.Application.Jobs;
using OpsPilot.Domain;
using OpsPilot.Domain.Integrations;
using OpsPilot.Domain.Investigations;

namespace OpsPilot.Application.Investigations.CreateInvestigation;

public sealed class CreateInvestigationHandler
{
    public const string OperationName = "CreateInvestigation";

    public const int IdempotencyKeyMaxLength = 255;

    private static readonly TimeSpan IdempotencyLifetime = TimeSpan.FromHours(24);

    private readonly WorkspaceAuthorization _authorization;
    private readonly ICurrentUser _currentUser;
    private readonly IInvestigationRepository _repository;
    private readonly IIntegrationRepository _integrations;
    private readonly IInvestigationJobScheduler _scheduler;
    private readonly IIdempotencyStore _idempotencyStore;
    private readonly IAuditWriter _audit;
    private readonly IUnitOfWork _unitOfWork;
    private readonly InvestigationOptions _options;
    private readonly TimeProvider _timeProvider;

    public CreateInvestigationHandler(
        WorkspaceAuthorization authorization,
        ICurrentUser currentUser,
        IInvestigationRepository repository,
        IIntegrationRepository integrations,
        IInvestigationJobScheduler scheduler,
        IIdempotencyStore idempotencyStore,
        IAuditWriter audit,
        IUnitOfWork unitOfWork,
        InvestigationOptions options,
        TimeProvider timeProvider
    )
    {
        this._authorization = authorization;
        this._currentUser = currentUser;
        this._repository = repository;
        this._integrations = integrations;
        this._scheduler = scheduler;
        this._idempotencyStore = idempotencyStore;
        this._audit = audit;
        this._unitOfWork = unitOfWork;
        this._options = options;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<InvestigationDetails>> HandleAsync(
        CreateInvestigationCommand command,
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

        if (command.IdempotencyKey is { } key && !IsValidKey(key))
        {
            return IdempotencyErrors.InvalidKey;
        }

        DateTimeOffset now = this._timeProvider.GetUtcNow();
        Result<Investigation> created = Investigation.Create(
            command.WorkspaceId,
            this._currentUser.UserId,
            command.Title,
            command.Description,
            command.From,
            command.To,
            command.IntegrationIds,
            TimeSpan.FromHours(this._options.MaximumTimeRangeHours),
            now,
            command.ServiceName,
            command.Impact
        );

        return created switch
        {
            Investigation investigation => await this.SaveAsync(investigation, command.IdempotencyKey, now, cancellationToken),
            Error error => error,
        };
    }

    private async Task<Result<InvestigationDetails>> SaveAsync(
        Investigation investigation,
        string? key,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        IdempotencyScope? scope = key is null
            ? null
            : new IdempotencyScope(investigation.WorkspaceId, investigation.CreatedByUserId, OperationName, key);
        string requestHash = Hash(investigation);

        for (int attempt = 0; attempt < ConcurrencyErrors.MaximumAttempts; attempt++)
        {
            IdempotencyEntry? existing = scope is null
                ? null
                : await this._idempotencyStore.FindAsync(scope, cancellationToken);
            if (existing is not null && existing.ExpiresAt > now)
            {
                return await this.ReplayAsync(investigation.WorkspaceId, existing, requestHash, cancellationToken);
            }

            Result usable = await this.CheckIntegrationsAsync(investigation, cancellationToken);
            if (usable is Error unusable)
            {
                return unusable;
            }

            if (scope is not null)
            {
                if (existing is not null)
                {
                    this._idempotencyStore.Remove(scope);
                }

                this._idempotencyStore.Add(
                    scope,
                    new IdempotencyEntry(requestHash, investigation.Id, now + IdempotencyLifetime),
                    now
                );
            }

            this._repository.Add(investigation);
            this._scheduler.Schedule(investigation, investigation.CreatedByUserId, JobType.RunInvestigation);
            this._audit.Add(new AuditEntry(AuditActorType.User, "Investigation.Created", AuditOutcome.Success)
            {
                WorkspaceId = investigation.WorkspaceId,
                ActorUserId = investigation.CreatedByUserId,
                ResourceType = "Investigation",
                ResourceId = investigation.Id,
            });

            if (await this._unitOfWork.SaveChangesAsync(cancellationToken) == SaveOutcome.Saved)
            {
                return InvestigationDetails.FromInvestigation(investigation);
            }
        }

        return ConcurrencyErrors.ConcurrentUpdate;
    }

    private async Task<Result> CheckIntegrationsAsync(Investigation investigation, CancellationToken cancellationToken)
    {
        IReadOnlyList<Integration> available = await this._integrations.ListAsync(
            investigation.WorkspaceId,
            cancellationToken
        );
        var statuses = available.ToDictionary(x => x.Id, x => x.Status);

        foreach (InvestigationIntegration selected in investigation.Integrations)
        {
            if (!statuses.TryGetValue(selected.IntegrationId, out IntegrationStatus status))
            {
                return InvestigationErrors.UnknownIntegration;
            }

            if (status == IntegrationStatus.Disabled)
            {
                return InvestigationErrors.IntegrationDisabled;
            }
        }

        return new Success();
    }

    private async Task<Result<InvestigationDetails>> ReplayAsync(
        Guid workspaceId,
        IdempotencyEntry entry,
        string requestHash,
        CancellationToken cancellationToken
    )
    {
        if (!string.Equals(entry.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return IdempotencyErrors.KeyReused;
        }

        Investigation? original = await this._repository.GetAsync(workspaceId, entry.ResourceId, cancellationToken);

        return original is null ? InvestigationErrors.NotFound : InvestigationDetails.FromInvestigation(original);
    }

    private static bool IsValidKey(string key) =>
        key.Length is > 0 and <= IdempotencyKeyMaxLength && key.All(character => character is >= ' ' and <= '~');

    private static string Hash(Investigation investigation)
    {
        byte[] request = JsonSerializer.SerializeToUtf8Bytes(new
        {
            investigation.Title,
            investigation.Description,
            investigation.Impact,
            investigation.ServiceName,
            From = investigation.TimeRange.From.UtcTicks,
            To = investigation.TimeRange.To.UtcTicks,
            IntegrationIds = investigation.Integrations.Select(x => x.IntegrationId).Order(),
        });

        return Convert.ToHexStringLower(SHA256.HashData(request));
    }
}
