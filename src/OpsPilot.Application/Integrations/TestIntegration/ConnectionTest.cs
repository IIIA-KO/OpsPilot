using OpsPilot.Domain;

namespace OpsPilot.Application.Integrations.TestIntegration;

public sealed record ConnectionTest(DateTimeOffset TestedAt, TimeSpan Duration, Error? Failure);
