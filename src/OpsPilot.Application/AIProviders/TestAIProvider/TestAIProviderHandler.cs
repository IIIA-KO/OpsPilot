using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Analysis;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.AIProviders.TestAIProvider;

public sealed class TestAIProviderHandler
{
    private const int MaximumOutputTokens = 256;

    // Holds no workspace data, so it needs no consent.
    private static readonly AIRequest Request = new(
        "This is a connection test. Answer with the JSON object only.",
        [new AIMessage(AIRole.User, """Answer with {"ok": true}.""")],
        """{"type":"object","additionalProperties":false,"required":["ok"],"properties":{"ok":{"type":"boolean"}}}"""
    );

    private readonly AIProviderChanges _changes;
    private readonly IAIProviderRepository _repository;
    private readonly AIProviderConnector _connector;
    private readonly AnalysisSlots _slots;
    private readonly IUnitOfWork _unitOfWork;
    private readonly AILimits _limits;
    private readonly TimeProvider _timeProvider;

    public TestAIProviderHandler(
        AIProviderChanges changes,
        IAIProviderRepository repository,
        AIProviderConnector connector,
        AnalysisSlots slots,
        IUnitOfWork unitOfWork,
        AILimits limits,
        TimeProvider timeProvider
    )
    {
        this._changes = changes;
        this._repository = repository;
        this._connector = connector;
        this._slots = slots;
        this._unitOfWork = unitOfWork;
        this._limits = limits;
        this._timeProvider = timeProvider;
    }

    public async Task<Result<AIProviderTest>> HandleAsync(
        TestAIProviderCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        Result access = await this._changes.AuthorizeAsync(command.WorkspaceId, cancellationToken);
        if (access is Error accessError)
        {
            return accessError;
        }

        AIProviderConnection? provider = await this._repository.GetAsync(
            command.WorkspaceId,
            command.ProviderId,
            cancellationToken
        );
        if (provider is null)
        {
            return AIProviderConnectionErrors.NotFound;
        }

        long started = this._timeProvider.GetTimestamp();
        Error? failure = await this.CheckAsync(provider, cancellationToken);
        TimeSpan duration = this._timeProvider.GetElapsedTime(started);
        DateTimeOffset now = this._timeProvider.GetUtcNow();

        // Busy says nothing about the provider, because no request was sent.
        if (failure != AIProviderErrors.Busy)
        {
            provider.RecordTest(failure is null, now);
            // A conflict means that the provider changed during the test. The result is about the old settings then,
            // so the caller gets it, but it is not stored.
            await this._unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new AIProviderTest(now, duration, failure);
    }

    private async Task<Error?> CheckAsync(AIProviderConnection provider, CancellationToken cancellationToken)
    {
        Result<IAIProvider> opened = this._connector.Connect(
            provider,
            TimeSpan.FromSeconds(this._limits.ConnectionTestTimeoutSeconds),
            MaximumOutputTokens
        );
        if (opened.Value is not IAIProvider connected)
        {
            return (Error)opened.Value!;
        }

        if (!this._slots.TryTakeForTest(provider.WorkspaceId))
        {
            return AIProviderErrors.Busy;
        }

        try
        {
            // Any answer proves the address, the key and the model, also one that is cut or refused.
            return await connected.CompleteAsync(Request, cancellationToken) is Error error ? error : null;
        }
        finally
        {
            this._slots.ReleaseTest(provider.WorkspaceId);
        }
    }
}
