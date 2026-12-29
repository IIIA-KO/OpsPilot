using Microsoft.AspNetCore.Identity;
using OpsPilot.Domain.Workspaces;

namespace OpsPilot.Infrastructure.Persistence.Records;

internal sealed class WorkspaceRecord
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool AIAnalysisEnabled { get; set; }

    public bool AIEvidenceRequestsEnabled { get; set; }

    public Guid? DefaultAIProviderId { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class UserRecord : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;

    public string? ExternalSubject { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class MembershipRecord
{
    public Guid Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public Guid UserId { get; set; }

    public WorkspaceRole Role { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
