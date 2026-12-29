namespace OpsPilot.Application.Investigations.CreateInvestigation;

public sealed record CreateInvestigationCommand(
    Guid WorkspaceId,
    string? Title,
    string? Description,
    DateTimeOffset? From,
    DateTimeOffset? To,
    IReadOnlyCollection<Guid>? IntegrationIds,
    string? IdempotencyKey = null,
    string? ServiceName = null,
    string? Impact = null
);
