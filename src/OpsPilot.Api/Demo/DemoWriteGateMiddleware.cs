using OpsPilot.Api.ApiResults;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Demo;

internal sealed class DemoWriteGateMiddleware
{
    private readonly RequestDelegate _next;

    public DemoWriteGateMiddleware(RequestDelegate next)
    {
        this._next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        string method = context.Request.Method;
        bool safe = HttpMethods.IsGet(method)
            || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method)
            || HttpMethods.IsTrace(method);
        EndpointMetadataCollection? metadata = context.GetEndpoint()?.Metadata;
        bool refused = safe
            ? metadata?.GetMetadata<RefusedInDemo>() is not null
            : metadata?.GetMetadata<AllowedInDemo>() is null;

        return refused && context.Request.Path.StartsWithSegments("/api/v1")
            ? ApiResult.Problem(DemoErrors.NotAllowed).ExecuteAsync(context)
            : this._next(context);
    }
}
