using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Abstractions;

public sealed record AccountWorkspace(Guid WorkspaceId, string Name, string Slug, WorkspaceRole Role);

public sealed record AccountProfile(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<AccountWorkspace> Workspaces
);

public sealed record VerifiedCredentials(Guid UserId, string SecurityStamp);

public interface IAccountService
{
    Task<Result<Guid>> RegisterAsync(
        string email,
        string displayName,
        string password,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<Result<VerifiedCredentials>> VerifyCredentialsAsync(
        string email,
        string password,
        string? deviceKey,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<Result<IssuedSession>> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        Guid keptSessionId,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<AccountProfile?> GetProfileAsync(Guid userId, CancellationToken cancellationToken);
}
