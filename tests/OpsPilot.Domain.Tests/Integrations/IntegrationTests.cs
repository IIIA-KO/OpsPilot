using OpsPilot.Domain.Integrations;

namespace OpsPilot.Domain.Tests.Integrations;

public sealed class IntegrationTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 14, 30, 0, TimeSpan.Zero);
    private static readonly ProtectedCredentials Secret = new([1, 2, 3], "1");

    [Fact]
    public void Create_ShouldStartPendingWithoutCredentials()
    {
        Integration integration = Create();

        Assert.Equal(IntegrationStatus.Pending, integration.Status);
        Assert.Null(integration.Credentials);
        Assert.Null(integration.LastValidatedAt);
    }

    [Fact]
    public void RecordTest_ShouldKeepTimeOfLastSuccess_WhenALaterTestFails()
    {
        Integration integration = Create();

        integration.RecordTest(succeeded: true, Now);
        integration.RecordTest(succeeded: false, Now.AddHours(1));

        Assert.Equal(IntegrationStatus.Error, integration.Status);
        Assert.Equal(Now, integration.LastValidatedAt);
    }

    [Fact]
    public void RecordTest_ShouldReturnError_WhenDisabled()
    {
        Integration integration = Create();
        integration.Disable(Now);

        Assert.Equal(IntegrationErrors.Disabled, Assert.IsType<Error>(integration.RecordTest(succeeded: true, Now).Value));
        Assert.Equal(IntegrationStatus.Disabled, integration.Status);
    }

    [Theory]
    [InlineData("http://example.com")]
    [InlineData("https://example.com:8443")]
    [InlineData("https://attacker.example")]
    public void Update_ShouldReturnErrorAndChangeNothing_WhenOriginChangesAndSecretIsStored(string url)
    {
        Integration integration = Create();
        integration.ReplaceCredentials(Secret, Now);

        Result result = integration.Update("New name", Endpoint(url), Settings(), Now);

        Assert.Equal(IntegrationErrors.CredentialsRequired, Assert.IsType<Error>(result.Value));
        Assert.Equal("Prometheus", integration.Name);
        Assert.Equal("https://example.com", integration.BaseUrl);
    }

    [Fact]
    public void Update_ShouldKeepSecretAndRequireNewTest_WhenOnlyPathChanges()
    {
        Integration integration = Create();
        integration.ReplaceCredentials(Secret, Now);
        integration.RecordTest(succeeded: true, Now);

        Assert.IsType<Success>(integration.Update("Prometheus", Endpoint("https://example.com/prom"), Settings(), Now).Value);

        Assert.NotNull(integration.Credentials);
        Assert.Equal(IntegrationStatus.Pending, integration.Status);
    }

    [Fact]
    public void Update_ShouldKeepStatus_WhenAddressIsUnchanged()
    {
        Integration integration = Create();
        integration.RecordTest(succeeded: true, Now);

        integration.Update("New name", Endpoint("https://example.com"), Settings(60), Now);

        Assert.Equal(IntegrationStatus.Active, integration.Status);
        Assert.Equal("New name", integration.Name);
        Assert.Equal(60, integration.Settings.TimeoutSeconds);
    }

    [Fact]
    public void ReplaceCredentials_ShouldRequireNewTest()
    {
        Integration integration = Create();
        integration.RecordTest(succeeded: true, Now);

        integration.ReplaceCredentials(Secret, Now);

        Assert.Equal(IntegrationStatus.Pending, integration.Status);
    }

    [Fact]
    public void DisabledIntegration_ShouldStayDisabledAndKeepSecret_UntilItIsEnabled()
    {
        Integration integration = Create();
        integration.ReplaceCredentials(Secret, Now);
        integration.Disable(Now);

        integration.Update("Prometheus", Endpoint("https://example.com/prom"), Settings(), Now);
        Assert.Equal(IntegrationStatus.Disabled, integration.Status);
        Assert.NotNull(integration.Credentials);

        integration.Enable(Now);
        Assert.Equal(IntegrationStatus.Pending, integration.Status);
    }

    [Theory]
    [InlineData(null, "Integrations.NameRequired")]
    [InlineData("  ", "Integrations.NameRequired")]
    [InlineData("a\u0007b", "Integrations.InvalidName")]
    public void ValidateName_ShouldReturnError_WhenNameIsNotUsable(string? name, string code)
    {
        Assert.Equal(code, Assert.IsType<Error>(Integration.ValidateName(name).Value).Code);
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(121, null)]
    [InlineData(30, "")]
    [InlineData(30, "1service")]
    [InlineData(30, "service\"} or up{a=\"")]
    public void Settings_ShouldReturnError_WhenTimeoutOrLabelIsInvalid(int timeout, string? label)
    {
        Assert.IsNotType<IntegrationSettings>(IntegrationSettings.Create(timeout, label, 30, 120).Value);
    }

    [Fact]
    public void Settings_ShouldUseDefaults_WhenNothingIsGiven()
    {
        IntegrationSettings settings =
            Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(null, null, 30, 120).Value);

        Assert.Equal(30, settings.TimeoutSeconds);
        Assert.Equal("service", settings.ServiceLabel);
    }

    private static Integration Create() =>
        Assert.IsType<Integration>(Integration.Create(
            Guid.NewGuid(),
            "Prometheus",
            IntegrationProviderType.Prometheus,
            Endpoint("https://example.com"),
            Settings(),
            Now
        ).Value);

    private static HttpEndpoint Endpoint(string url) =>
        Assert.IsType<HttpEndpoint>(HttpEndpoint.Create(url, IntegrationErrors.InvalidBaseUrl).Value);

    private static IntegrationSettings Settings(int timeout = 30) =>
        Assert.IsType<IntegrationSettings>(IntegrationSettings.Create(timeout, null, 30, 120).Value);
}
