using OpsPilot.AI.Abstractions;
using OpsPilot.Application.Abstractions;
using OpsPilot.Application.AIProviders;
using OpsPilot.Domain;
using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Application.Tests.AIProviders;

public sealed class AIProviderValidatorTests : IAIEndpointPolicy
{
    [Theory]
    [InlineData(AIProviderKind.Anthropic, 32_000, 32_000)]
    [InlineData(AIProviderKind.OpenAICompatible, 32_000, 16_000)]
    [InlineData(AIProviderKind.Anthropic, 20_000, 20_000)]
    public void Validate_ShouldUseTheOutputLimitOfTheProvider_WhenNoneIsGiven(AIProviderKind kind, int maximum, int expected)
    {
        var validator = new AIProviderValidator(this, new AILimits { MaximumOutputTokens = maximum });
        var input = new AIProviderInput { Name = "Main", Model = "model", BaseUrl = "https://ai.example.com", ApiKey = "test-key" };

        ValidAIProvider valid = Assert.IsType<ValidAIProvider>(validator.Validate(kind, input).Value);

        Assert.Equal(expected, valid.Limits.MaximumOutputTokens);
    }

    bool IAIEndpointPolicy.AllowsConfiguration(HttpEndpoint endpoint) => true;
}
