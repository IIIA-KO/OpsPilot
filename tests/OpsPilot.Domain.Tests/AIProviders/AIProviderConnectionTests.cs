using OpsPilot.Domain.AIProviders;

namespace OpsPilot.Domain.Tests.AIProviders;

public sealed class AIProviderConnectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly AIProviderLimits Limits = AIProviderLimits.Of(60, 32_000, 16_000);
    private static readonly ProtectedCredentials Key = new([1, 2, 3], "1");

    [Fact]
    public void Create_ShouldStartWithoutConsentKeyOrTest()
    {
        AIProviderConnection provider = Create();

        Assert.False(provider.HasConsent);
        Assert.Null(provider.ApiKey);
        Assert.Null(provider.LastValidatedAt);
        Assert.Equal(("Claude", "model"), (provider.Name, provider.Model));
    }

    [Theory]
    [InlineData(" ", "model", "AiProviders.NameRequired")]
    [InlineData("a\nb", "model", "AiProviders.InvalidName")]
    [InlineData("Claude", "", "AiProviders.InvalidModel")]
    [InlineData("Claude", "a\tb", "AiProviders.InvalidModel")]
    public void Create_ShouldReturnError_WhenNameOrModelIsWrong(string name, string model, string code)
    {
        Result<AIProviderConnection> result = AIProviderConnection.Create(
            Guid.NewGuid(), name, AIProviderKind.Anthropic, Endpoint("https://ai.example.com"), model, Limits, Now);

        Assert.Equal(code, Assert.IsType<Error>(result.Value).Code);
    }

    [Theory]
    [InlineData("https://ai.example.com/v1", true)]
    [InlineData("https://ai.example.com/other", false)]
    public void Update_ShouldKeepConsentOnlyForTheSameAddress(string address, bool kept)
    {
        AIProviderConnection provider = Create();
        provider.SetApiKey(Key, Now);
        provider.GrantConsent(Guid.NewGuid(), Now);

        Assert.IsType<Success>(provider.Update("New", Endpoint(address), "model", Limits, null, Now).Value);

        Assert.Equal(kept, provider.HasConsent);
        Assert.NotNull(provider.ApiKey);
    }

    [Theory]
    [InlineData("https://other.example.com/v1")]
    [InlineData("http://ai.example.com/v1")]
    [InlineData("https://ai.example.com:8443/v1")]
    public void Update_ShouldNeedTheKeyAgain_WhenTheServerChanges(string address)
    {
        AIProviderConnection provider = Create();
        provider.SetApiKey(Key, Now);

        Assert.Equal(
            AIProviderConnectionErrors.ApiKeyRequiredAgain,
            provider.Update("New", Endpoint(address), "other", Limits, null, Now).Value
        );
        Assert.Equal(("Claude", "model"), (provider.Name, provider.Model));
        Assert.IsType<Success>(provider.Update("New", Endpoint(address), "other", Limits, Key, Now).Value);
    }

    [Fact]
    public void Update_ShouldForgetTheTest_WhenTheModelChanges()
    {
        AIProviderConnection provider = Create();
        provider.RecordTest(succeeded: true, Now);

        provider.Update("Claude", Endpoint("https://ai.example.com/v1"), "other", Limits, null, Now);

        Assert.Null(provider.LastValidatedAt);
    }

    [Fact]
    public void Consent_ShouldReportOnlyRealChanges()
    {
        AIProviderConnection provider = Create();

        Assert.True(provider.GrantConsent(Guid.NewGuid(), Now));
        Assert.False(provider.GrantConsent(Guid.NewGuid(), Now));
        Assert.True(provider.WithdrawConsent(Now));
        Assert.False(provider.WithdrawConsent(Now));
        Assert.Null(provider.ConsentedByUserId);
    }

    [Fact]
    public void MarkDeleted_ShouldWipeKeyAndConsent()
    {
        AIProviderConnection provider = Create();
        provider.SetApiKey(Key, Now);
        provider.GrantConsent(Guid.NewGuid(), Now);

        provider.MarkDeleted(Now);

        Assert.Null(provider.ApiKey);
        Assert.False(provider.HasConsent);
        Assert.Equal(Now, provider.DeletedAt);
    }

    [Fact]
    public void Limits_ShouldReportEveryWrongValueAndStayBelowTheMaximum()
    {
        var maximum = AIProviderLimits.Of(300, 200_000, 32_000);

        ValidationError error = Assert.IsType<ValidationError>(AIProviderLimits.Of(301, 11_999, 999).CheckedAgainst(maximum).Value);

        Assert.Equal(
            ["AiProviders.InvalidTimeout", "AiProviders.InvalidInputTokens", "AiProviders.InvalidOutputTokens"],
            error.Errors.Select(x => x.Code)
        );
        Assert.Equal(maximum, maximum.CheckedAgainst(maximum).Value);
        Assert.Equal(AIProviderLimits.Of(300, 32_000, 32_000), AIProviderLimits.Of(900, 32_000, 64_000).CappedAt(maximum));
    }

    private static HttpEndpoint Endpoint(string address) =>
        Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(address, AIProviderConnectionErrors.InvalidBaseUrl).Value);

    private static AIProviderConnection Create() =>
        Assert.IsType<AIProviderConnection>(AIProviderConnection.Create(
            Guid.NewGuid(),
            " Claude ",
            AIProviderKind.Anthropic,
            Endpoint("https://ai.example.com/v1"),
            "model",
            Limits,
            Now
        ).Value);
}
