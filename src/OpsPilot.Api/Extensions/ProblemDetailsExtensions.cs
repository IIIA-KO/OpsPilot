using System.Diagnostics;

namespace OpsPilot.Api.Extensions;

internal static class ProblemDetailsExtensions
{
    extension(IServiceCollection services)
    {
        public void AddApiProblemDetails()
        {
            services.AddProblemDetails(options => options.CustomizeProblemDetails = Customize);
        }
    }

    private static void Customize(ProblemDetailsContext context)
    {
        if (context.ProblemDetails.Status >= StatusCodes.Status500InternalServerError)
        {
            context.ProblemDetails.Detail = null;
        }

        context.ProblemDetails.Extensions.TryAdd("code", ToErrorCode(context.ProblemDetails.Status));
        context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
    }

    private static string ToErrorCode(int? status) =>
        status switch
        {
            StatusCodes.Status400BadRequest => "General.BadRequest",
            StatusCodes.Status401Unauthorized => "General.Unauthorized",
            StatusCodes.Status403Forbidden => "General.Forbidden",
            StatusCodes.Status404NotFound => "General.NotFound",
            StatusCodes.Status405MethodNotAllowed => "General.MethodNotAllowed",
            StatusCodes.Status409Conflict => "General.Conflict",
            StatusCodes.Status413PayloadTooLarge => "General.PayloadTooLarge",
            StatusCodes.Status415UnsupportedMediaType => "General.UnsupportedMediaType",
            StatusCodes.Status422UnprocessableEntity => "General.UnprocessableEntity",
            StatusCodes.Status429TooManyRequests => "General.RateLimitExceeded",
            StatusCodes.Status502BadGateway => "General.BadGateway",
            StatusCodes.Status503ServiceUnavailable => "General.ServiceUnavailable",
            StatusCodes.Status504GatewayTimeout => "General.GatewayTimeout",
            < StatusCodes.Status500InternalServerError => "General.RequestRejected",
            _ => "General.ServerFailure",
        };
}
