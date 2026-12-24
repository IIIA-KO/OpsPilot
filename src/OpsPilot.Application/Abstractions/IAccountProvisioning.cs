using OpsPilot.Domain;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Application.Abstractions;

public sealed record NewOwner(
    string Email,
    string DisplayName,
    string Password,
    string WorkspaceName,
    string? WorkspaceSlug
);

public sealed record NewMember(
    string Email,
    string DisplayName,
    string Password,
    string WorkspaceSlug,
    WorkspaceRole Role
);

public sealed record ProvisionedAccount(Guid UserId, Guid WorkspaceId, string WorkspaceSlug);

public interface IAccountProvisioning
{
    Task<Result<ProvisionedAccount>> CreateOwnerAsync(NewOwner owner, CancellationToken cancellationToken);

    Task<Result<ProvisionedAccount>> AddUserAsync(NewMember member, CancellationToken cancellationToken);

    Task<Result> AddMemberAsync(
        string email,
        string workspaceSlug,
        WorkspaceRole role,
        CancellationToken cancellationToken
    );

    Task<Result> ChangeRoleAsync(
        string email,
        string workspaceSlug,
        WorkspaceRole role,
        CancellationToken cancellationToken
    );

    Task<Result> RemoveMemberAsync(string email, string workspaceSlug, CancellationToken cancellationToken);

    Task<Result> DisableAsync(string email, bool allowOwnerless, CancellationToken cancellationToken);

    Task<Result> EnableAsync(string email, CancellationToken cancellationToken);

    Task<Result> ResetPasswordAsync(string email, string newPassword, CancellationToken cancellationToken);
}
