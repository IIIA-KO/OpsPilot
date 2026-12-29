namespace OpsPilot.Application.Evidence;

public sealed class EvidenceRequestOptions
{
    public const string SectionName = "EvidenceRequests";

    public int MaximumRounds { get; init; } = 2;

    public int MaximumRequests { get; init; } = 6;

    public int MaximumRequestsPerRound { get; init; } = 3;

    public int MaximumLookbackMinutes { get; init; } = 60;

    public int MaximumItemsPerRequest { get; init; } = 50;

    public int MaximumBytesPerRequest { get; init; } = 262_144;

    public int CollectionTimeLimitSeconds { get; init; } = 60;

    public bool IsValid =>
        this is
        {
            MaximumRounds: >= 0 and <= 5,
            MaximumRequests: >= 1 and <= 30,
            MaximumRequestsPerRound: >= 1 and <= 10,
            MaximumLookbackMinutes: >= 0 and <= 1440,
            MaximumItemsPerRequest: >= 1 and <= 500,
            MaximumBytesPerRequest: >= 32_768 and <= 10_485_760,
            CollectionTimeLimitSeconds: >= 1 and <= 600,
        };
}
