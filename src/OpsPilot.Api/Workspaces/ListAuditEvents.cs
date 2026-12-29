using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Application;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.Workspaces.ListAuditEvents;
using OpsPilot.Domain;

namespace OpsPilot.Api.Workspaces;

internal sealed class ListAuditEvents : IEndpoint
{
    private static readonly Error InvalidCategory = Error.Validation(
        "General.InvalidCategory",
        "category must be people, investigations, integrations, aiProviders or workspace."
    );

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("workspaces/{workspaceId:guid}/audit-events", HandleAsync)
            .WithTags(Tags.Workspaces)
            .WithName("ListAuditEvents")
            .WithSummary("List what happened in a workspace, newest first, as an Owner or Admin. Sign-ins belong to an account and are not included.")
            .Produces<PagedResponse<AuditEventResponse>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        [AsParameters] Request request,
        ListAuditEventsHandler handler,
        CancellationToken cancellationToken
    )
    {
        string[]? resourceTypes = request.Category?.ToUpperInvariant() switch
        {
            null => [],
            "PEOPLE" => ["WorkspaceMembership", "WorkspaceInvitation"],
            "INVESTIGATIONS" => ["Investigation", "RcaDocument"],
            "INTEGRATIONS" => ["Integration"],
            "AIPROVIDERS" => ["AIProvider"],
            "WORKSPACE" => ["Workspace"],
            _ => null,
        };
        if (resourceTypes is null)
        {
            return ApiResult.Problem(InvalidCategory);
        }

        Result<PagedResult<AuditEventDetails>> result = await handler.HandleAsync(
            workspaceId,
            new AuditEventFilter(resourceTypes, request.PersonId, request.From, request.To),
            request.Page,
            request.PageSize,
            cancellationToken
        );

        return result switch
        {
            PagedResult<AuditEventDetails> events => Results.Ok(
                PagedResponse<AuditEventResponse>.From(events, AuditEventResponse.From)
            ),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(
        string? Category,
        Guid? PersonId,
        DateTimeOffset? From,
        DateTimeOffset? To,
        int? Page,
        int? PageSize
    );
}
