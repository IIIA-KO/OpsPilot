using OpsPilot.Api.ApiResults;
using OpsPilot.Application.Demo;

namespace OpsPilot.Api.Demo;

internal sealed class DemoWriteGateMiddleware
{
    private readonly RequestDelegate _next;
    private readonly DemoOptions _demo;

    public DemoWriteGateMiddleware(RequestDelegate next, DemoOptions demo)
    {
        this._next = next;
        this._demo = demo;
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
            : metadata?.GetMetadata<AllowedInDemo>() is not { } allowed || allowed.OnlyLive && !this._demo.IsLive;

        return refused && context.Request.Path.StartsWithSegments("/api/v1")
            ? ApiResult.Problem(DemoErrors.NotAllowed).ExecuteAsync(context)
            : this._next(context);
    }
}
