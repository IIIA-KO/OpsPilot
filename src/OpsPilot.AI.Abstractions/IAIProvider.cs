using OpsPilot.Domain;

namespace OpsPilot.AI.Abstractions;

public interface IAIProvider
{
    string Name { get; }

    string Model { get; }

    Task<Result<AICompletion>> CompleteAsync(AIRequest request, CancellationToken cancellationToken);
}

public sealed record AIRequest(string Instructions, IReadOnlyList<AIMessage> Messages, string ResponseSchema);

public sealed record AIMessage(AIRole Role, string Text);

public enum AIRole
{
    User = 0,
    Assistant = 1,
}

public sealed record AICompletion(
    string Text,
    AIFinishReason FinishReason,
    int? InputTokens,
    int? OutputTokens,
    int? ThinkingTokens = null
);

public enum AIFinishReason
{
    Completed = 0,
    Truncated = 1,
    Refused = 2,
}
