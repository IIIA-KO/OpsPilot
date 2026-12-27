using OpsPilot.Application.Integrations;
using OpsPilot.Application.Integrations.TestIntegration;
using OpsPilot.Domain.Integrations;

namespace OpsPilot.Api.Integrations;

internal static class IntegrationMapping
{
    public static string ToApi(IntegrationStatus status) =>
        status switch
        {
            IntegrationStatus.Pending => "pending",
            IntegrationStatus.Active => "active",
            IntegrationStatus.Disabled => "disabled",
            IntegrationStatus.Error => "error",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };

    public static string ToApi(IntegrationProviderType providerType) =>
        providerType switch
        {
            IntegrationProviderType.Prometheus => "prometheus",
            IntegrationProviderType.Loki => "loki",
            _ => throw new ArgumentOutOfRangeException(nameof(providerType), providerType, null),
        };

    public static IntegrationProviderType? FromApi(string? provider) =>
        provider switch
        {
            "prometheus" => IntegrationProviderType.Prometheus,
            "loki" => IntegrationProviderType.Loki,
            _ => null,
        };
}

internal sealed record IntegrationSummaryResponse(
    Guid Id,
    string Name,
    string Provider,
    string Status,
    bool AuthenticationConfigured,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset CreatedAt
)
{
    public static IntegrationSummaryResponse From(IntegrationDetails details) =>
        new(
            details.Id,
            details.Name,
            IntegrationMapping.ToApi(details.ProviderType),
            IntegrationMapping.ToApi(details.Status),
            details.AuthenticationConfigured,
            details.LastValidatedAt,
            details.CreatedAt
        );
}

internal sealed record IntegrationListResponse(IReadOnlyList<IntegrationSummaryResponse> Items);

internal sealed record IntegrationConfigurationResponse(string BaseUrl, int TimeoutSeconds, string ServiceLabel);

internal sealed record IntegrationResponse(
    Guid Id,
    string Name,
    string Provider,
    IntegrationConfigurationResponse Configuration,
    string Status,
    bool AuthenticationConfigured,
    DateTimeOffset? LastValidatedAt,
    DateTimeOffset CreatedAt
)
{
    public static IntegrationResponse From(IntegrationDetails details) =>
        new(
            details.Id,
            details.Name,
            IntegrationMapping.ToApi(details.ProviderType),
            new IntegrationConfigurationResponse(details.BaseUrl, details.TimeoutSeconds, details.ServiceLabel),
            IntegrationMapping.ToApi(details.Status),
            details.AuthenticationConfigured,
            details.LastValidatedAt,
            details.CreatedAt
        );
}

internal sealed record ConnectionTestResponse(
    string Status,
    DateTimeOffset TestedAt,
    long DurationMs,
    string? ErrorCode,
    string? Message
)
{
    public static ConnectionTestResponse From(ConnectionTest test) =>
        new(
            test.Failure is null ? "successful" : "failed",
            test.TestedAt,
            (long)test.Duration.TotalMilliseconds,
            test.Failure?.Code,
            test.Failure?.Description
        );
}
