namespace OpsPilot.Application.Abstractions;

public sealed record WorkspaceDetails(Guid Id, string Name, string Slug, DateTimeOffset CreatedAt);

public interface IWorkspaceRepository
{
    Task<WorkspaceDetails?> GetAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task RenameAsync(Guid workspaceId, string name, CancellationToken cancellationToken);
}
