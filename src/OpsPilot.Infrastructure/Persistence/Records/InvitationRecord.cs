using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class InvitationRecord
{
    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public string Email { get; set; } = string.Empty;

    public string NormalizedEmail { get; set; } = string.Empty;

    public WorkspaceRole Role { get; set; }

    public byte[] CodeHash { get; set; } = [];

    public Guid InvitedByUserId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }
}
