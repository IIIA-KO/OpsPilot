using OpsPilot.Domain;

namespace OpsPilot.Api.ApiResults;

internal static class ApiResult
{
    public static IResult Problem(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);

        return Results.Problem(
            title: GetTitle(error),
            detail: GetDetail(error),
            type: GetType(error.Type),
            statusCode: GetStatusCode(error.Type),
            extensions: GetExtensions(error)
        );

        static string GetTitle(Error error) =>
            error.Type switch
            {
                ErrorType.Validation => error.Code,
                ErrorType.Problem => error.Code,
                ErrorType.NotFound => error.Code,
                ErrorType.Conflict => error.Code,
                ErrorType.Unauthorized => error.Code,
                ErrorType.Forbidden => error.Code,
                ErrorType.TooManyRequests => error.Code,
                ErrorType.Unavailable => error.Code,
                _ => "Server failure",
            };

        static string GetDetail(Error error) =>
            error.Type switch
            {
                ErrorType.Validation => error.Description,
                ErrorType.Problem => error.Description,
                ErrorType.NotFound => error.Description,
                ErrorType.Conflict => error.Description,
                ErrorType.Unauthorized => error.Description,
                ErrorType.Forbidden => error.Description,
                ErrorType.TooManyRequests => error.Description,
                ErrorType.Unavailable => error.Description,
                _ => "An unexpected error occurred",
            };

        static string GetType(ErrorType errorType) =>
            errorType switch
            {
                ErrorType.Validation => "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                ErrorType.Problem => "https://tools.ietf.org/html/rfc9110#section-15.5.1",
                ErrorType.NotFound => "https://tools.ietf.org/html/rfc9110#section-15.5.5",
                ErrorType.Conflict => "https://tools.ietf.org/html/rfc9110#section-15.5.10",
                ErrorType.Unauthorized => "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                ErrorType.Forbidden => "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                ErrorType.TooManyRequests => "https://tools.ietf.org/html/rfc6585#section-4",
                ErrorType.Unavailable => "https://tools.ietf.org/html/rfc9110#section-15.6.4",
                _ => "https://tools.ietf.org/html/rfc9110#section-15.6.1",
            };

        static int GetStatusCode(ErrorType errorType) =>
            errorType switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.Problem => StatusCodes.Status400BadRequest,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.TooManyRequests => StatusCodes.Status429TooManyRequests,
                ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
                _ => StatusCodes.Status500InternalServerError,
            };

        static Dictionary<string, object?>? GetExtensions(Error error)
        {
            if (error.Type == ErrorType.Failure)
            {
                return null;
            }

            var extensions = new Dictionary<string, object?> { { "code", error.Code } };

            if (error is ValidationError validationError)
            {
                extensions.Add("errors", validationError.Errors.Select(e => new { e.Code, e.Description }));
            }

            return extensions;
        }
    }
}
