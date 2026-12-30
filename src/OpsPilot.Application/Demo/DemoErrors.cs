using OpsPilot.Domain;

namespace OpsPilot.Application.Demo;

public static class DemoErrors
{
    public static readonly Error NotAllowed =
        Error.Forbidden("Demo.NotAllowed", "This change is not allowed in the public demo.");

    public static readonly Error NotPrepared =
        Error.Conflict("Demo.NotPrepared", "The demo is not prepared yet.");

    public static readonly Error OtherWorkspaces = Error.Conflict(
        "Demo.OtherWorkspaces",
        "The database holds a workspace that is not the demo's. A demo needs a database of its own."
    );

    public static readonly Error AccountMismatch = Error.Conflict(
        "Demo.AccountMismatch",
        "A demo account is missing, disabled or has another role or membership than the demo gives it."
    );

    public static readonly Error HostNotAllowed = Error.Conflict(
        "Demo.HostNotAllowed",
        "Security:IntegrationEndpoints:AllowedHosts must list the hosts of Demo:PrometheusUrl and Demo:LokiUrl."
    );

    public static readonly Error Unavailable =
        Error.Unavailable("Demo.Unavailable", "The sample system is not available right now.");

    public static readonly Error IncidentNotFound =
        Error.NotFound("Demo.IncidentNotFound", "The incident does not exist.");

    public static readonly Error IncidentRunning = Error.Conflict(
        "Demo.IncidentRunning",
        "An incident is running or the sample system still needs quiet time."
    );

    public static readonly Error RunNotFound =
        Error.NotFound("Demo.RunNotFound", "The incident run does not exist.");

    public static readonly Error NotReady =
        Error.Conflict("Demo.NotReady", "The incident has not produced enough telemetry yet.");

    public static readonly Error DailyLimitReached = Error.TooManyRequests(
        "Demo.DailyLimitReached",
        "The demo has used up its investigations for today."
    );
}
