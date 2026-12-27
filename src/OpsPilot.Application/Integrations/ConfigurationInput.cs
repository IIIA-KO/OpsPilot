namespace OpsPilot.Application.Integrations;

public sealed record ConfigurationInput(string? BaseUrl, int? TimeoutSeconds, string? ServiceLabel);
