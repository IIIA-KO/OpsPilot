using OpsPilot.Application.Abstractions;

namespace OpsPilot.Api.Workspaces;

internal sealed record WorkspaceResponse(Guid Id, string Name, string Slug, DateTimeOffset CreatedAt)
{
    public static WorkspaceResponse From(WorkspaceDetails workspace) =>
        new(workspace.Id, workspace.Name, workspace.Slug, workspace.CreatedAt);
}

internal sealed record MemberResponse(
    Guid UserId,
    string DisplayName,
    string Email,
    string Role,
    bool IsActive,
    DateTimeOffset JoinedAt
)
{
    public static MemberResponse From(WorkspaceMember member) =>
        new(member.UserId, member.DisplayName, member.Email, member.Role.ToString(), member.IsActive, member.JoinedAt);
}

internal sealed record InvitationListResponse(IReadOnlyList<InvitationResponse> Items);

internal sealed record InvitationResponse(
    Guid Id,
    string Email,
    string Role,
    string InvitedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt
)
{
    public static InvitationResponse From(WorkspaceInvitation invitation) =>
        new(
            invitation.Id,
            invitation.Email,
            invitation.Role.ToString(),
            invitation.InvitedBy,
            invitation.CreatedAt,
            invitation.ExpiresAt
        );
}

// A class, because a record would print the code in ToString.
internal sealed class IssuedInvitationResponse
{
    public required InvitationResponse Invitation { get; init; }

    public required string Code { get; init; }
}

internal sealed record InvitationPreviewResponse(
    string WorkspaceName,
    string Email,
    string Role,
    string InvitedBy,
    DateTimeOffset ExpiresAt
)
{
    public static InvitationPreviewResponse From(InvitationPreview preview) =>
        new(preview.WorkspaceName, preview.Email, preview.Role.ToString(), preview.InvitedBy, preview.ExpiresAt);
}

internal sealed record AcceptedInvitationResponse(Guid WorkspaceId);

internal sealed record AuditEventResponse(
    Guid Id,
    string Action,
    string Outcome,
    string ActorType,
    Guid? ActorUserId,
    string? ActorName,
    string? ResourceType,
    Guid? ResourceId,
    string? ResourceName,
    IReadOnlyDictionary<string, string> Metadata,
    DateTimeOffset CreatedAt
)
{
    public static AuditEventResponse From(AuditEventDetails details) =>
        new(
            details.Id,
            details.Action,
            details.Outcome.ToString(),
            details.ActorType.ToString(),
            details.ActorUserId,
            details.ActorName,
            details.ResourceType,
            details.ResourceId,
            details.ResourceName,
            details.Metadata,
            details.CreatedAt
        );
}
