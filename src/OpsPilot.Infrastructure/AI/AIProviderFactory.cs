using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;

namespace OpsPilot.Infrastructure.AI;

internal sealed class AIProviderFactory : IAIProviderFactory
{
    private readonly Func<IAIHttpClient, AIProviderSettings, IAIProvider> _create;
    private readonly IAIHttpClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LoggingAIProvider> _logger;

    public AIProviderFactory(
        Func<IAIHttpClient, AIProviderSettings, IAIProvider> create,
        IAIHttpClient client,
        TimeProvider timeProvider,
        ILogger<LoggingAIProvider> logger
    )
    {
        this._create = create;
        this._client = client;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    public IAIProvider Create(AIProviderSettings settings) =>
        new LoggingAIProvider(this._create(this._client, settings), this._timeProvider, this._logger);
}
