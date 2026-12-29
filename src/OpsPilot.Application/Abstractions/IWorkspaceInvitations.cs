using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Abstractions;

public sealed record WorkspaceInvitation(
    Guid Id,
    string Email,
    WorkspaceRole Role,
    string InvitedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt
);

// A class, because a record would print the code in ToString.
public sealed class IssuedInvitation
{
    public required WorkspaceInvitation Invitation { get; init; }

    public required string Code { get; init; }
}

public sealed record InvitationPreview(
    string WorkspaceName,
    string Email,
    WorkspaceRole Role,
    string InvitedBy,
    DateTimeOffset ExpiresAt
);

public interface IWorkspaceInvitations
{
    Task<IReadOnlyList<WorkspaceInvitation>> ListAsync(Guid workspaceId, CancellationToken cancellationToken);

    Task<Result<IssuedInvitation>> CreateAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid actorSessionId,
        string email,
        WorkspaceRole role,
        CancellationToken cancellationToken
    );

    Task<Result> RevokeAsync(
        Guid workspaceId,
        Guid actorUserId,
        Guid invitationId,
        CancellationToken cancellationToken
    );

    Task<Result<InvitationPreview>> PreviewAsync(string code, CancellationToken cancellationToken);

    // Creates the account for the invited address and joins it to the workspace.
    Task<Result<ProvisionedAccount>> RegisterAsync(
        string code,
        string displayName,
        string password,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<Result<ProvisionedAccount>> AcceptAsync(
        string code,
        Guid userId,
        ClientInfo? client,
        CancellationToken cancellationToken
    );

    Task<int> RemoveExpiredAsync(CancellationToken cancellationToken);
}
