using Microsoft.Extensions.Logging;
using OpsPilot.AI.Abstractions;
using OpsPilot.Domain;

namespace OpsPilot.Infrastructure.AI;

// Counts tokens of every call, also of the ones whose answer is rejected later.
internal sealed partial class LoggingAIProvider : IAIProvider
{
    private readonly IAIProvider _provider;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LoggingAIProvider> _logger;

    public LoggingAIProvider(IAIProvider provider, TimeProvider timeProvider, ILogger<LoggingAIProvider> logger)
    {
        this._provider = provider;
        this._timeProvider = timeProvider;
        this._logger = logger;
    }

    public string Name => this._provider.Name;

    public string Model => this._provider.Model;

    public async Task<Result<AICompletion>> CompleteAsync(AIRequest request, CancellationToken cancellationToken)
    {
        long started = this._timeProvider.GetTimestamp();
        Result<AICompletion> result = await this._provider.CompleteAsync(request, cancellationToken);
        if (result is AICompletion completion)
        {
            this.LogCompletion(
                this.Name,
                this.Model,
                completion.FinishReason,
                completion.InputTokens,
                completion.OutputTokens,
                completion.ThinkingTokens,
                (long)this._timeProvider.GetElapsedTime(started).TotalMilliseconds
            );
        }

        return result;
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "AI provider {Provider} answered with model {Model}: {FinishReason}, {InputTokens} input tokens, {OutputTokens} output tokens, {ThinkingTokens} of them for thinking, {DurationMs} ms"
    )]
    private partial void LogCompletion(
        string provider,
        string model,
        AIFinishReason finishReason,
        int? inputTokens,
        int? outputTokens,
        int? thinkingTokens,
        long durationMs
    );
}
