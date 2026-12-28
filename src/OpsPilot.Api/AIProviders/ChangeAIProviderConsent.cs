using OpsPilot.Api.ApiResults;
using OpsPilot.Api.Endpoints;
using OpsPilot.Api.RateLimiting;
using OpsPilot.Application.AIProviders;
using OpsPilot.Application.AIProviders.ChangeAIProviderConsent;
using OpsPilot.Domain;

namespace OpsPilot.Api.AIProviders;

internal sealed class ChangeAIProviderConsent : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut("workspaces/{workspaceId:guid}/ai-providers/{providerId:guid}/consent", HandleAsync)
            .RequireRateLimiting(RateLimitingExtensions.AIProviderManagementPolicy)
            .WithTags(Tags.AIProviders)
            .WithName("ChangeAIProviderConsent")
            .WithSummary("Allow or stop sending redacted evidence to an AI provider, as an Owner or Admin. Consent repeats the address that it is for.")
            .Produces<AIProviderResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);
    }

    private static async Task<IResult> HandleAsync(
        Guid workspaceId,
        Guid providerId,
        Request request,
        ChangeAIProviderConsentHandler handler,
        CancellationToken cancellationToken
    )
    {
        Result<AIProviderDetails> result = await handler.HandleAsync(
            new ChangeAIProviderConsentCommand(workspaceId, providerId, request.Allowed, request.BaseUrl),
            cancellationToken
        );

        return result switch
        {
            AIProviderDetails details => Results.Ok(AIProviderResponse.From(details)),
            Error error => ApiResult.Problem(error),
        };
    }

    internal sealed record Request(bool? Allowed, string? BaseUrl);
}
